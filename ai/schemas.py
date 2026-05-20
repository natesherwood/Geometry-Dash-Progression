"""Pydantic types for the agent service.

These mirror the C# DTOs the API service sends/expects. Keep field names in
camelCase to match ASP.NET's default JSON convention so the two sides
serialize compatibly without explicit aliasing on every model.
"""
from __future__ import annotations

from typing import Literal, Optional

from pydantic import BaseModel, ConfigDict, Field


_camel = ConfigDict(
    populate_by_name=True,
    alias_generator=lambda s: s if s.islower() and "_" not in s else
        s[0] + s.title().replace("_", "")[1:] if "_" in s else s,
)


class LevelSummary(BaseModel):
    model_config = _camel
    gd_level_id: int = Field(alias="gdLevelId")
    name: str
    difficulty: Optional[int] = None
    tier: Optional[str] = None
    aredl_position: Optional[int] = Field(default=None, alias="aredlPosition")
    skills: dict[str, int] = Field(default_factory=dict)


class CandidateLevel(LevelSummary):
    model_config = _camel
    strong_score: float = Field(alias="strongScore")
    weak_score: float = Field(alias="weakScore")
    final_score: float = Field(alias="finalScore")


class Shortlists(BaseModel):
    model_config = _camel
    comfort: list[CandidateLevel]
    stretch: list[CandidateLevel]
    reach: list[CandidateLevel]


class UserContext(BaseModel):
    model_config = _camel
    user_id: int = Field(alias="userId")
    tier: Optional[str]
    profile: dict[str, float]            # skill -> 0..100
    strong_skills: list[str] = Field(alias="strongSkills")
    weak_skills: list[str] = Field(alias="weakSkills")
    completion_count: int = Field(alias="completionCount")
    recent_completions: list[LevelSummary] = Field(
        default_factory=list, alias="recentCompletions")
    recently_dismissed: list[LevelSummary] = Field(
        default_factory=list, alias="recentlyDismissed")


class RecommendRequest(BaseModel):
    model_config = _camel
    user: UserContext
    shortlists: Shortlists


Confidence = Literal["plausible", "stretch", "aspirational"]


class Pick(BaseModel):
    model_config = _camel
    level_id: int = Field(alias="levelId")
    confidence: Confidence
    reasoning: str


class RecommendResponse(BaseModel):
    model_config = _camel
    comfort: Optional[Pick] = None
    stretch: Optional[Pick] = None
    reach: Optional[Pick] = None
    llm_call_id: Optional[int] = Field(default=None, alias="llmCallId")
    stub: bool = False                   # true when no ANTHROPIC_API_KEY was set
