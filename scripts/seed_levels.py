"""
Seed Postgres with GDDP + AREDL level data.

Idempotent: safe to re-run; rows are upserted by primary key. Designed to be the
one-shot bootstrap AND the daily refresh job.

Data sources (verified 2026-05-11, see _research/VERIFICATION.md):

  GDDP — single JSON published by the mod author at:
      https://raw.githubusercontent.com/Minemaker0430/gddp-mod-database/main/main-list.json

      Top-level keys: main, legacy, bonus, monthly, level-data, skillset-data,
                      medals, database-version.

      main[i]: {
          name, description, sprite, plusSprite, saveID,
          levelIDs: [gd_level_id, ...],   # ordered
          reqLevels: int,                  # completions needed to rank up
          textEffects: {...}
      }
      legacy[i] / bonus[i] / monthly[i]: same shape, no reqLevels.
      level-data[gd_level_id] = {
          name, difficulty (0..15),
          skillsets: [skillset_key, ...],  # categorical
          xp: { skill: rating(0..3) },     # 10 fixed keys
          startpos-copy: int (ignored)
      }
      skillset-data[key] = { display-name, type, description, sprite }
          type ∈ {none, gamemode, misc, platformer, special}

  AREDL — public REST API:
      Base: https://api.aredl.net/v2/api
      GET /aredl/levels?exclude_legacy=true  -> array of Level objects, sorted by
                                                position (1 = hardest extreme demon).
      GET /aredl/levels/{level_id}            -> ResolvedLevel by UUID or GD id.

      Level: {
          id (uuid), name, position, points, legacy (bool), level_id (gd id),
          two_player, tags: [string,...], description, song, ...
      }

Run:
    python scripts/seed_levels.py
        # Uses DATABASE_URL env var; defaults to localhost.

The script prints a summary block at the end with row counts you can paste into
a PR / verification log.
"""
from __future__ import annotations

import json
import os
import sys
import time
from dataclasses import dataclass
from typing import Any

import psycopg
import requests

GDDP_URL  = "https://raw.githubusercontent.com/Minemaker0430/gddp-mod-database/main/main-list.json"
AREDL_URL = "https://api.aredl.net/v2/api/aredl/levels?exclude_legacy=true"

DEFAULT_DB = "postgresql://postgres:postgres@localhost:5432/gdcoach"

# The 10 numeric skill dimensions GDDP rates per level. Locked here so the
# recommender code can rely on the column set without re-deriving it.
SKILL_DIMS = (
    "chokepoints", "duals", "fastPaced", "cps", "memory",
    "nerve",       "ship",  "swing",     "timings", "wave",
)


@dataclass
class Counts:
    tiers: int = 0
    skillsets: int = 0
    gddp_levels: int = 0
    aredl_levels: int = 0
    skill_ratings: int = 0
    level_tags: int = 0
    tier_levels: int = 0
    aredl_only: int = 0
    both: int = 0


def fetch_json(url: str, label: str) -> Any:
    print(f"  GET {url}")
    t0 = time.time()
    r = requests.get(url, timeout=60)
    r.raise_for_status()
    data = r.json()
    print(f"    {label}: {len(r.content)/1024:.0f} KB in {time.time()-t0:.2f}s")
    return data


def seed_skillsets(cur, skillset_data: dict[str, dict]) -> int:
    rows = [
        (k, v.get("display-name", k), v.get("type", "none"),
         v.get("description"), v.get("sprite"))
        for k, v in skillset_data.items()
    ]
    cur.executemany(
        """
        INSERT INTO skillsets (key, display_name, type, description, sprite)
        VALUES (%s, %s, %s, %s, %s)
        ON CONFLICT (key) DO UPDATE SET
            display_name = EXCLUDED.display_name,
            type         = EXCLUDED.type,
            description  = EXCLUDED.description,
            sprite       = EXCLUDED.sprite
        """,
        rows,
    )
    return len(rows)


def seed_tiers(cur, gddp: dict) -> int:
    rows: list[tuple] = []
    for category in ("main", "legacy", "bonus", "monthly"):
        for ord_, tier in enumerate(gddp.get(category, [])):
            rows.append((
                tier["saveID"] if "saveID" in tier else _synth_save_id(category, ord_, tier),
                tier.get("name", ""),
                category,
                ord_,
                tier.get("reqLevels"),
                tier.get("description"),
            ))
    cur.executemany(
        """
        INSERT INTO tiers (save_id, name, category, ord, req_levels, description)
        VALUES (%s, %s, %s, %s, %s, %s)
        ON CONFLICT (save_id) DO UPDATE SET
            name        = EXCLUDED.name,
            category    = EXCLUDED.category,
            ord         = EXCLUDED.ord,
            req_levels  = EXCLUDED.req_levels,
            description = EXCLUDED.description
        """,
        rows,
    )
    return len(rows)


def _synth_save_id(category: str, ord_: int, tier: dict) -> str:
    # Monthly tiers don't carry an explicit saveID in older snapshots.
    if "month" in tier and "year" in tier:
        return f"{category}-{tier['year']}-{tier['month']:02d}"
    return f"{category}-{ord_}"


def seed_levels_gddp(cur, gddp: dict, counts: Counts) -> None:
    level_data: dict[str, dict] = gddp["level-data"]

    # 1) Upsert one row per level. source = 'gddp' for now; AREDL pass flips
    #    matching rows to 'both' and adds rank/points.
    level_rows = [
        (int(lid), v.get("name", ""), v.get("difficulty"))
        for lid, v in level_data.items()
    ]
    cur.executemany(
        """
        INSERT INTO levels (gd_level_id, name, difficulty, source)
        VALUES (%s, %s, %s, 'gddp')
        ON CONFLICT (gd_level_id) DO UPDATE SET
            name        = EXCLUDED.name,
            difficulty  = EXCLUDED.difficulty,
            source      = CASE WHEN levels.source = 'aredl' THEN 'both'
                               ELSE 'gddp' END,
            updated_at  = NOW()
        """,
        level_rows,
    )
    counts.gddp_levels = len(level_rows)

    # 2) Skill ratings (10 per level).
    rating_rows: list[tuple] = []
    for lid, v in level_data.items():
        xp = v.get("xp") or {}
        for skill in SKILL_DIMS:
            rating_rows.append((int(lid), skill, int(xp.get(skill, 0))))
    cur.executemany(
        """
        INSERT INTO level_skill_ratings (gd_level_id, skill, rating)
        VALUES (%s, %s, %s)
        ON CONFLICT (gd_level_id, skill) DO UPDATE SET rating = EXCLUDED.rating
        """,
        rating_rows,
    )
    counts.skill_ratings = len(rating_rows)

    # 3) Categorical tags. Only insert when the tag exists in skillsets; the
    #    FK on level_tags would reject otherwise, and a missing tag is a data
    #    bug we want to surface — collect them and warn at the end.
    known_keys = {row[0] for row in cur.execute("SELECT key FROM skillsets").fetchall()}
    tag_rows: list[tuple] = []
    unknown_tags: dict[str, int] = {}
    for lid, v in level_data.items():
        for tag in v.get("skillsets", []) or []:
            if tag in known_keys:
                tag_rows.append((int(lid), tag))
            else:
                unknown_tags[tag] = unknown_tags.get(tag, 0) + 1
    if tag_rows:
        cur.executemany(
            """
            INSERT INTO level_tags (gd_level_id, tag) VALUES (%s, %s)
            ON CONFLICT (gd_level_id, tag) DO NOTHING
            """,
            tag_rows,
        )
    counts.level_tags = len(tag_rows)
    if unknown_tags:
        print(f"  WARN: {sum(unknown_tags.values())} level→tag references point at "
              f"unknown skillset keys: {sorted(unknown_tags.items(), key=lambda x: -x[1])[:5]}")


def seed_tier_levels(cur, gddp: dict) -> int:
    rows: list[tuple] = []
    for category in ("main", "legacy", "bonus", "monthly"):
        for ord_outer, tier in enumerate(gddp.get(category, [])):
            save_id = tier.get("saveID") or _synth_save_id(category, ord_outer, tier)
            for ord_inner, lid in enumerate(tier.get("levelIDs", [])):
                rows.append((save_id, int(lid), ord_inner))
    cur.executemany(
        """
        INSERT INTO tier_levels (save_id, gd_level_id, ord)
        VALUES (%s, %s, %s)
        ON CONFLICT (save_id, gd_level_id) DO UPDATE SET ord = EXCLUDED.ord
        """,
        rows,
    )
    return len(rows)


def seed_aredl(cur, aredl: list[dict], counts: Counts) -> None:
    # AREDL rows are upserted by gd_level_id. If a level already exists from
    # GDDP, source flips to 'both'; otherwise it lands as 'aredl' only.
    rows = [
        (
            int(lvl["level_id"]),
            lvl.get("name", ""),
            int(lvl["position"]) if lvl.get("position") is not None else None,
            int(lvl["points"])   if lvl.get("points")   is not None else None,
            bool(lvl.get("legacy", False)),
        )
        for lvl in aredl
        if lvl.get("level_id") is not None
    ]
    cur.executemany(
        """
        INSERT INTO levels (gd_level_id, name, aredl_position, aredl_points, aredl_legacy, source)
        VALUES (%s, %s, %s, %s, %s, 'aredl')
        ON CONFLICT (gd_level_id) DO UPDATE SET
            aredl_position = EXCLUDED.aredl_position,
            aredl_points   = EXCLUDED.aredl_points,
            aredl_legacy   = EXCLUDED.aredl_legacy,
            source         = CASE WHEN levels.source = 'gddp' THEN 'both'
                                  ELSE 'aredl' END,
            updated_at     = NOW()
        """,
        rows,
    )
    counts.aredl_levels = len(rows)


def main() -> int:
    db_url = os.environ.get("DATABASE_URL", DEFAULT_DB)
    print(f"== gd-coach seeder ==")
    print(f"  DATABASE_URL = {db_url}")

    print("\n[1/3] Fetch data")
    gddp  = fetch_json(GDDP_URL,  "GDDP main-list.json")
    aredl = fetch_json(AREDL_URL, "AREDL levels")

    counts = Counts()
    print("\n[2/3] Seed DB")
    with psycopg.connect(db_url) as conn:
        with conn.cursor() as cur:
            counts.skillsets   = seed_skillsets(cur, gddp["skillset-data"])
            counts.tiers       = seed_tiers(cur, gddp)
            seed_levels_gddp(cur, gddp, counts)
            counts.tier_levels = seed_tier_levels(cur, gddp)
            seed_aredl(cur, aredl, counts)

            # Source breakdown after both passes
            cur.execute("SELECT source, COUNT(*) FROM levels GROUP BY source")
            for src, n in cur.fetchall():
                if src == "aredl": counts.aredl_only = n
                if src == "both":  counts.both = n

        conn.commit()

    print("\n[3/3] Verification queries")
    with psycopg.connect(db_url) as conn, conn.cursor() as cur:
        cur.execute("SELECT COUNT(*) FROM levels")
        total_levels = cur.fetchone()[0]
        cur.execute("SELECT COUNT(DISTINCT gd_level_id) FROM level_skill_ratings")
        rated_levels = cur.fetchone()[0]
        cur.execute("SELECT COUNT(*) FROM tiers WHERE category = 'main'")
        main_tiers = cur.fetchone()[0]

    print(f"""
  ---- summary --------------------------------------------------
  tiers (all categories)   : {counts.tiers}
  tiers main category      : {main_tiers}              (expected 16)
  skillsets                : {counts.skillsets}              (expected 62)
  levels total             : {total_levels}
  levels GDDP-rated        : {counts.gddp_levels}             (expected >= 500)
  levels AREDL-listed      : {counts.aredl_levels}            (expected >= 100)
  levels in both sources   : {counts.both}
  levels AREDL only        : {counts.aredl_only}
  level_skill_ratings      : {counts.skill_ratings}            (= GDDP levels x 10)
  level_tags               : {counts.level_tags}
  tier_levels rows         : {counts.tier_levels}
  rated levels (distinct)  : {rated_levels}
  ---------------------------------------------------------------
""")
    # Spec §12 acceptance gate — fail loudly if we ever fall below.
    if counts.gddp_levels < 500 or counts.aredl_levels < 100 or main_tiers != 16:
        print("FAIL: seed did not meet acceptance bar.", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
