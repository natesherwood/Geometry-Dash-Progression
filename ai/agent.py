"""Claude tool-use agent loop, with a deterministic stub fallback.

The agent receives the user's profile + tier and the deterministic shortlists
already computed by the C# API, then either:

  * (real) Runs a Claude tool-use loop. Each turn Claude may call one of the
    read tools (get_user_profile / get_level_details / search_levels /
    get_aredl_neighbors). The loop exits the first time Claude calls
    submit_recommendations, whose `input` is the final 3-slot picks.

  * (stub) Picks the highest-scoring candidate per slot from the provided
    shortlist and writes a templated reasoning. Lets the whole product run
    end-to-end with ANTHROPIC_API_KEY unset (free dev mode).

Both paths log to llm_calls so observability stays consistent.
"""
from __future__ import annotations

import json
import os
import time
from typing import Any, Optional

from db import acquire
from schemas import (
    Pick, RecommendRequest, RecommendResponse,
)
from tools import TOOLS, call_tool

SYSTEM_PROMPT = """You are a Geometry Dash skill coach.

You will receive a user's skill profile, tier, and three candidate shortlists
(comfort, stretch, reach). For each slot, inspect the candidates, optionally
use tools to look up details or alternatives, and pick the final level. Then
call submit_recommendations with all three.

Rules:
- Comfort must build confidence in the user's strongest skills.
- Stretch must introduce a weakness while keeping a familiar strong skill.
- Reach must be a realistic long-term target, not a meme pick.
- Never pick a level the user dismissed in the last 30 days.
- Reasoning per pick: 2-3 sentences, concrete about which skills the level
  builds. No hype words ("amazing", "incredible"). Write like a coach, not
  a marketer.
- Prefer the shortlists. Use search_levels only if every shortlist candidate
  is unsuitable, and you have a maximum of 2 search_levels calls per request.
"""

MAX_TURNS = 8
MAX_SEARCH_CALLS = 2


async def run_agent(req: RecommendRequest) -> RecommendResponse:
    api_key = os.environ.get("ANTHROPIC_API_KEY")
    if not api_key:
        return await _stub_agent(req)

    # Lazy import so the service can boot without the SDK installed in stub-only deployments.
    import anthropic

    model = os.environ.get("ANTHROPIC_MODEL", "claude-sonnet-4-6")
    client = anthropic.AsyncAnthropic(api_key=api_key)

    user_msg = json.dumps({
        "user": req.user.model_dump(by_alias=False),
        "shortlists": req.shortlists.model_dump(by_alias=False),
    }, default=str)
    messages: list[dict[str, Any]] = [{"role": "user", "content": user_msg}]

    in_tokens = out_tokens = 0
    search_calls = 0
    error: Optional[str] = None
    final: Optional[dict[str, Any]] = None
    t0 = time.time()

    try:
        for _ in range(MAX_TURNS):
            resp = await client.messages.create(
                model=model, system=SYSTEM_PROMPT, tools=TOOLS,
                max_tokens=2048, messages=messages,
            )
            in_tokens  += resp.usage.input_tokens
            out_tokens += resp.usage.output_tokens

            if resp.stop_reason != "tool_use":
                error = f"unexpected_stop_reason: {resp.stop_reason}"
                break

            # Append the assistant turn verbatim so tool_use_ids stay valid.
            messages.append({"role": "assistant", "content": resp.content})

            tool_results: list[dict[str, Any]] = []
            terminal = None
            for block in resp.content:
                if block.type != "tool_use":
                    continue
                if block.name == "submit_recommendations":
                    terminal = block.input
                    break
                if block.name == "search_levels":
                    search_calls += 1
                    if search_calls > MAX_SEARCH_CALLS:
                        tool_results.append({
                            "type": "tool_result", "tool_use_id": block.id,
                            "content": json.dumps({"error": "search_quota_exhausted"}),
                        })
                        continue
                payload = await call_tool(block.name, block.input)
                tool_results.append({
                    "type": "tool_result", "tool_use_id": block.id, "content": payload,
                })

            if terminal is not None:
                final = terminal
                break

            messages.append({"role": "user", "content": tool_results})

        if final is None and error is None:
            error = "agent_exhausted_turns"

    except Exception as e:
        error = f"{type(e).__name__}: {e}"

    latency_ms = int((time.time() - t0) * 1000)

    if final is not None:
        comfort = Pick.model_validate(final["comfort"])
        stretch = Pick.model_validate(final["stretch"])
        reach   = Pick.model_validate(final["reach"])
    else:
        # Fall back to the stub picks so the user still sees something.
        stub = await _stub_picks(req)
        comfort, stretch, reach = stub["comfort"], stub["stretch"], stub["reach"]

    llm_call_id = await _log_call(
        req.user.user_id, "recommend", model,
        in_tokens, out_tokens, latency_ms,
        request_summary=user_msg[:2000],
        response_summary=(json.dumps(final, default=str)[:2000] if final else ""),
        error=error,
    )

    return RecommendResponse(
        comfort=comfort, stretch=stretch, reach=reach,
        llm_call_id=llm_call_id, stub=(error is not None),
    )


async def _stub_agent(req: RecommendRequest) -> RecommendResponse:
    t0 = time.time()
    picks = await _stub_picks(req)
    latency_ms = int((time.time() - t0) * 1000)
    llm_call_id = await _log_call(
        req.user.user_id, "recommend_stub", "stub",
        0, 0, latency_ms,
        request_summary=f"shortlist sizes: comfort={len(req.shortlists.comfort)} "
                        f"stretch={len(req.shortlists.stretch)} reach={len(req.shortlists.reach)}",
        response_summary=json.dumps({k: v.model_dump(by_alias=False) for k, v in picks.items()}),
        error=None,
    )
    return RecommendResponse(stub=True, llm_call_id=llm_call_id, **picks)


async def _stub_picks(req: RecommendRequest) -> dict[str, Pick]:
    """Pick the top-scoring candidate per slot. Reasoning is templated, not coached."""
    def pick(slot: str, conf: str, lst) -> Optional[Pick]:
        if not lst:
            return None
        top = max(lst, key=lambda c: c.final_score)
        dominant = max(top.skills.items(), key=lambda kv: kv[1], default=(None, 0))
        return Pick(
            level_id=top.gd_level_id,
            confidence=conf,
            reasoning=(
                f"[stub] Top-scoring {slot} candidate from the deterministic shortlist. "
                f"Strongest skill on this level: {dominant[0]} (rating {dominant[1]}/3). "
                f"Final score {top.final_score:.1f}."
            ),
        )

    return {
        "comfort": pick("comfort", "plausible",   req.shortlists.comfort),
        "stretch": pick("stretch", "stretch",     req.shortlists.stretch),
        "reach":   pick("reach",   "aspirational", req.shortlists.reach),
    }


async def _log_call(
    user_id: int, purpose: str, model: str,
    in_tokens: int, out_tokens: int, latency_ms: int,
    request_summary: str, response_summary: str, error: Optional[str],
) -> int:
    async with acquire() as conn:
        row = await conn.fetchrow(
            """
            INSERT INTO llm_calls
                (user_id, purpose, model, input_tokens, output_tokens, latency_ms,
                 request_summary, response_summary, error)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)
            RETURNING id
            """,
            user_id, purpose, model, in_tokens, out_tokens, latency_ms,
            request_summary, response_summary, error,
        )
    return int(row["id"])
