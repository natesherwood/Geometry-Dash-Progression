"""FastAPI entrypoint for the agent service.

Single endpoint: POST /agent/recommend. The C# API sends the user context and
deterministic shortlists; this service runs the Claude tool-use loop (or its
stub) and returns final picks + reasoning per slot.
"""
from __future__ import annotations

import os
from contextlib import asynccontextmanager

from fastapi import FastAPI

from agent import run_agent
from db import Db
from schemas import RecommendRequest, RecommendResponse


@asynccontextmanager
async def lifespan(app: FastAPI):
    await Db.connect()
    yield
    await Db.close()


app = FastAPI(title="gd-coach agent", lifespan=lifespan)


@app.get("/health")
async def health() -> dict:
    has_key = bool(os.environ.get("ANTHROPIC_API_KEY"))
    return {
        "status": "ok",
        "mode": "live" if has_key else "stub",
        "model": os.environ.get("ANTHROPIC_MODEL", "claude-sonnet-4-6"),
    }


@app.post("/agent/recommend", response_model=RecommendResponse)
async def recommend(req: RecommendRequest) -> RecommendResponse:
    return await run_agent(req)
