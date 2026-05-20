"""Smoke test for the stub agent against a real seeded Postgres.

Requires the gdcoach DB to be reachable at DATABASE_URL and at least one user
(user_id=1) with completions present. Run from the ai/ directory:

    pytest -q tests/test_agent_stub.py
"""
import os
import sys

import pytest

sys.path.insert(0, os.path.dirname(os.path.dirname(__file__)))

from agent import run_agent  # noqa: E402
from db import Db            # noqa: E402
from schemas import (        # noqa: E402
    CandidateLevel, RecommendRequest, Shortlists, UserContext,
)


def _candidate(lid: int, name: str, tier: str, skills: dict, score: float) -> CandidateLevel:
    return CandidateLevel(
        gdLevelId=lid, name=name, tier=tier, difficulty=0,
        aredlPosition=None, skills=skills,
        strongScore=score, weakScore=0.0, finalScore=score,
    )


@pytest.fixture(scope="session", autouse=True)
def _ensure_no_api_key():
    os.environ.pop("ANTHROPIC_API_KEY", None)


@pytest.mark.asyncio
async def test_stub_returns_top_candidate_per_slot():
    req = RecommendRequest(
        user=UserContext(
            userId=1, tier="Beginner",
            profile={"memory": 100.0, "ship": 80.0, "wave": 70.0, "swing": 0.0},
            strongSkills=["memory", "ship", "wave"],
            weakSkills=["swing", "duals", "cps"],
            completionCount=10,
        ),
        shortlists=Shortlists(
            comfort=[
                _candidate(1, "low",  "Beginner", {"memory": 1}, 100),
                _candidate(2, "high", "Beginner", {"memory": 3}, 300),
            ],
            stretch=[
                _candidate(3, "the only one", "Bronze",  {"ship": 3, "duals": 2}, 500),
            ],
            reach=[
                _candidate(4, "best",  "Silver", {"memory": 3, "ship": 3}, 600),
                _candidate(5, "worst", "Silver", {"memory": 1},            120),
            ],
        ),
    )

    resp = await run_agent(req)

    assert resp.stub is True
    assert resp.comfort.level_id == 2  # highest finalScore in the comfort shortlist
    assert resp.stretch.level_id == 3
    assert resp.reach.level_id == 4

    # Reasoning is templated but should mention the dominant skill on the level.
    assert "memory" in resp.comfort.reasoning.lower()

    # llm_call should have been logged.
    pool = await Db.connect()
    async with pool.acquire() as conn:
        row = await conn.fetchrow(
            "SELECT model, error FROM llm_calls WHERE id = $1", resp.llm_call_id)
    assert row is not None
    assert row["model"] == "stub"
    assert row["error"] is None
