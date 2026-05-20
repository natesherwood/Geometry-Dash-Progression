"""Read-only tools the agent invokes during its tool-use loop.

Each tool comes in two flavors:
  * the implementation (an async function over an asyncpg connection)
  * a Claude `tool` definition (name, description, input_schema) advertised to
    the model.

The terminal tool, `submit_recommendations`, has no DB-side implementation —
calling it signals the agent loop to exit with the model's chosen picks.
"""
from __future__ import annotations

import json
from typing import Any

import asyncpg

from db import acquire

# ---- tool implementations --------------------------------------------------

async def get_user_profile(user_id: int) -> dict[str, Any]:
    """Profile + tier + recent completions + recently-dismissed levels."""
    async with acquire() as conn:
        completions = await conn.fetch(
            """
            SELECT c.gd_level_id, l.name, l.difficulty
            FROM completions c JOIN levels l ON l.gd_level_id = c.gd_level_id
            WHERE c.user_id = $1
            ORDER BY c.completed_at DESC
            LIMIT 10
            """, user_id)

        dismissed = await conn.fetch(
            """
            SELECT r.gd_level_id, l.name, l.difficulty
            FROM recommendations r JOIN levels l ON l.gd_level_id = r.gd_level_id
            WHERE r.user_id = $1 AND r.dismissed
              AND r.generated_at >= NOW() - INTERVAL '30 days'
            ORDER BY r.generated_at DESC LIMIT 10
            """, user_id)

    return {
        "user_id": user_id,
        "recent_completions": [dict(r) for r in completions],
        "recently_dismissed": [dict(r) for r in dismissed],
    }


async def get_level_details(level_id: int) -> dict[str, Any]:
    """Full detail on one level — name, tier, difficulty, skills, AREDL info."""
    async with acquire() as conn:
        level = await conn.fetchrow(
            """
            SELECT gd_level_id, name, difficulty, aredl_position, aredl_points,
                   source
            FROM levels WHERE gd_level_id = $1
            """, level_id)
        if level is None:
            return {"error": "unknown_level", "level_id": level_id}

        skills = await conn.fetch(
            "SELECT skill, rating FROM level_skill_ratings WHERE gd_level_id = $1",
            level_id)

        tier = await conn.fetchval(
            """
            SELECT t.name FROM tier_levels tl
            JOIN tiers t ON t.save_id = tl.save_id
            WHERE tl.gd_level_id = $1 AND t.category = 'main'
            LIMIT 1
            """, level_id)

        tags = await conn.fetch(
            "SELECT tag FROM level_tags WHERE gd_level_id = $1", level_id)

    return {
        **dict(level),
        "tier": tier,
        "skills": {r["skill"]: r["rating"] for r in skills},
        "tags": [r["tag"] for r in tags],
    }


async def search_levels(
    tier: str | None = None,
    min_aredl_rank: int | None = None,
    max_aredl_rank: int | None = None,
    requires_skills: list[str] | None = None,
    excludes_skills: list[str] | None = None,
    limit: int = 20,
) -> list[dict[str, Any]]:
    """Filter the catalog. Used by the agent when the shortlist is unsatisfactory."""
    limit = max(1, min(limit, 50))

    where = ["1=1"]
    args: list[Any] = []
    if tier is not None:
        args.append(tier.lower()); where.append(f"t.save_id = ${len(args)}")
    if min_aredl_rank is not None:
        args.append(min_aredl_rank); where.append(f"l.aredl_position >= ${len(args)}")
    if max_aredl_rank is not None:
        args.append(max_aredl_rank); where.append(f"l.aredl_position <= ${len(args)}")

    sql = f"""
        SELECT DISTINCT l.gd_level_id, l.name, l.difficulty, l.aredl_position,
                        t.name AS tier_name
        FROM levels l
        LEFT JOIN tier_levels tl ON tl.gd_level_id = l.gd_level_id
        LEFT JOIN tiers t ON t.save_id = tl.save_id AND t.category = 'main'
        WHERE {' AND '.join(where)}
        ORDER BY l.gd_level_id
        LIMIT {limit}
    """

    async with acquire() as conn:
        rows = await conn.fetch(sql, *args)
        if not rows:
            return []

        # Optional skill filters require a follow-up join on ratings.
        ids = [r["gd_level_id"] for r in rows]
        ratings = await conn.fetch(
            "SELECT gd_level_id, skill, rating FROM level_skill_ratings "
            "WHERE gd_level_id = ANY($1::bigint[])", ids)

    by_lvl: dict[int, dict[str, int]] = {}
    for r in ratings:
        by_lvl.setdefault(r["gd_level_id"], {})[r["skill"]] = r["rating"]

    def keep(lid: int) -> bool:
        s = by_lvl.get(lid, {})
        if requires_skills and not all(s.get(k, 0) > 0 for k in requires_skills):
            return False
        if excludes_skills and any(s.get(k, 0) > 0 for k in excludes_skills):
            return False
        return True

    return [
        {**dict(r), "skills": by_lvl.get(r["gd_level_id"], {})}
        for r in rows if keep(r["gd_level_id"])
    ]


async def get_aredl_neighbors(rank: int, window: int = 10) -> list[dict[str, Any]]:
    """Levels at adjacent AREDL positions."""
    window = max(1, min(window, 25))
    async with acquire() as conn:
        rows = await conn.fetch(
            """
            SELECT gd_level_id, name, difficulty, aredl_position
            FROM levels
            WHERE aredl_position BETWEEN $1 AND $2
            ORDER BY aredl_position
            """, max(1, rank - window), rank + window)
    return [dict(r) for r in rows]


# ---- Claude tool definitions ----------------------------------------------

_PICK_SCHEMA = {
    "type": "object",
    "properties": {
        "level_id":   {"type": "integer"},
        "confidence": {"type": "string",
                       "enum": ["plausible", "stretch", "aspirational"]},
        "reasoning":  {"type": "string"},
    },
    "required": ["level_id", "confidence", "reasoning"],
}


TOOLS: list[dict[str, Any]] = [
    {
        "name": "get_user_profile",
        "description": (
            "Look up the user's recent completion history and recently-dismissed "
            "recommendations. Useful when deciding whether a candidate would feel "
            "like a repeat or has been rejected before."
        ),
        "input_schema": {
            "type": "object",
            "properties": {"user_id": {"type": "integer"}},
            "required": ["user_id"],
        },
    },
    {
        "name": "get_level_details",
        "description": (
            "Full detail on one level by GD level id — tier, difficulty, the 10 "
            "numeric skill ratings (0..3), and categorical tags."
        ),
        "input_schema": {
            "type": "object",
            "properties": {"level_id": {"type": "integer"}},
            "required": ["level_id"],
        },
    },
    {
        "name": "search_levels",
        "description": (
            "Filter the catalog. Use only when every candidate in the provided "
            "shortlists is unsuitable. Max 2 calls per recommendation."
        ),
        "input_schema": {
            "type": "object",
            "properties": {
                "tier":             {"type": "string"},
                "min_aredl_rank":   {"type": "integer"},
                "max_aredl_rank":   {"type": "integer"},
                "requires_skills":  {"type": "array", "items": {"type": "string"}},
                "excludes_skills":  {"type": "array", "items": {"type": "string"}},
                "limit":            {"type": "integer", "maximum": 50},
            },
        },
    },
    {
        "name": "get_aredl_neighbors",
        "description": "List levels at AREDL positions near a given rank.",
        "input_schema": {
            "type": "object",
            "properties": {
                "rank":   {"type": "integer"},
                "window": {"type": "integer"},
            },
            "required": ["rank"],
        },
    },
    {
        "name": "submit_recommendations",
        "description": (
            "Submit the final 3-slot picks and exit the loop. Each pick has a "
            "level_id from the user's tier band, a confidence label, and 2-3 "
            "sentences of concrete coaching reasoning that names the skills the "
            "level will build. No marketing language."
        ),
        "input_schema": {
            "type": "object",
            "properties": {
                "comfort": _PICK_SCHEMA,
                "stretch": _PICK_SCHEMA,
                "reach":   _PICK_SCHEMA,
            },
            "required": ["comfort", "stretch", "reach"],
        },
    },
]


TOOL_IMPLS = {
    "get_user_profile":    get_user_profile,
    "get_level_details":   get_level_details,
    "search_levels":       search_levels,
    "get_aredl_neighbors": get_aredl_neighbors,
}


async def call_tool(name: str, args: dict[str, Any]) -> str:
    """Dispatch a tool call. Returns a JSON string suitable for tool_result."""
    impl = TOOL_IMPLS.get(name)
    if impl is None:
        return json.dumps({"error": f"unknown tool: {name}"})
    try:
        result = await impl(**args)
    except TypeError as e:
        return json.dumps({"error": f"bad args: {e}"})
    return json.dumps(result, default=str)
