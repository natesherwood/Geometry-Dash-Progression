# Geometry-Dash-Progression
# gd-coach
> Full-stack AI coach for Geometry Dash. A Claude tool-use agent picks your next 3 levels (comfort / stretch / reach) based on your skill profile and your progression along the GDDP demon list.

---

## Table of contents

- [What this is](#what-this-is)
- [Why the agent matters](#why-the-agent-matters)
- [Architecture](#architecture)
- [Features](#features)
- [Tech stack](#tech-stack)
- [Quickstart](#quickstart)
- [Project structure](#project-structure)
- [The recommender](#the-recommender)
- [Database schema](#database-schema)
- [API reference](#api-reference)
- [The Claude agent loop](#the-claude-agent-loop)
- [Testing](#testing)
- [Docker deployment](#docker-deployment)
- [Data sources](#data-sources)
- [Discrepancies from the original spec](#discrepancies-from-the-original-spec)
- [Roadmap](#roadmap)
- [Acknowledgments](#acknowledgments)

---

## What this is

Geometry Dash players grind for years through the **GDDP** (Geometry Dash Demon Progression), a 16-tier ladder from Beginner → Obsidian. Picking the *right next level* is the hardest meta-problem: too easy and you stagnate; too hard and you burn out.

`gd-coach` solves the picking problem:

1. **Tracks** your completed levels and partial attempts.
2. **Builds** a 10-dimension skill profile from each level's metadata (`memory`, `timings`, `ship`, `swing`, `wave`, `cps`, `chokepoints`, `nerve`, `duals`, `fastPaced`).
3. **Shortlists** five candidates per slot using a deterministic scoring function over your strong/weak skills.
4. **Sends** that shortlist to a Claude tool-use agent, which inspects candidates, may consult more data, and submits a typed `{comfort, stretch, reach}` pick with 2–3 sentences of coaching reasoning per slot.

The agent never invents level ids out of thin air. It picks from the shortlist (or from a bounded `search_levels` extension), and its output is structured by a terminal tool — no fragile JSON-string parsing.

## Why the agent matters

This isn't "wrap an LLM around a recommender for flavor text."

> A deterministic recommender produces a **shortlist** of candidates per slot, then the agent **uses tools** (`get_user_profile`, `get_level_details`, `search_levels`, `get_aredl_neighbors`) to inspect candidates, reject ones the user has already dismissed, optionally widen the search, and make the **final pick + reasoning** per slot. Output is enforced via a `submit_recommendations` tool-use schema.

That separation lets the deterministic side be auditable and fast (≈100ms for the shortlist) while the LLM handles the parts where judgement matters: rejecting candidates the user already dismissed, weighing strong-vs-weak-skill mix, and writing per-pick reasoning that names the specific skills the level will build.

**Stub mode** lets the entire product run end-to-end without an Anthropic API key. When `ANTHROPIC_API_KEY` is unset, the agent service picks the top-scored shortlist candidate per slot and writes a templated reasoning. Every call (live or stub) is logged to `llm_calls` for cost + latency observability.

## Architecture

```
┌──────────┐   /api/*   ┌──────────────┐   /agent/recommend   ┌──────────────┐
│ frontend │ ─────────► │   api (C#)   │ ──────────────────► │  ai (Python) │
│ React+TS │            │ ASP.NET 8 +  │                      │   FastAPI    │
│ Tailwind │ ◄───────── │   EF Core    │ ◄────────────────── │ + anthropic  │
└──────────┘   JSON     └──────┬───────┘    picks + log       └──────┬───────┘
                               │                                     │
                               ▼                                     ▼
                       ┌─────────────────────────────────────────────────┐
                       │                Postgres 16                      │
                       │  catalog (tiers / levels / ratings / tags) +    │
                       │  users + completions + attempts +               │
                       │  recommendations + skill_snapshots + llm_calls  │
                       └─────────────────────────────────────────────────┘
                                            ▲
                                            │  one-shot seed (idempotent)
                                            │
                                     ┌──────────────┐
                                     │  seed_levels │ ── GDDP mod-database
                                     │   (Python)   │ ── AREDL public API
                                     └──────────────┘
```

**Why two backend services?** The C# side does CRUD, JWT auth, EF Core, and the deterministic recommender — strongly typed, fast cold-start, the kind of code you want in a controller. The Python side runs the Claude tool-use loop because the `anthropic` SDK is Python-first and async/await maps cleanly to the multi-turn message protocol. Both share one Postgres schema; the AI service is read-only there except for `llm_calls`.

## Features

### Dashboard (`/`)
- 10-axis Recharts radar of your normalized skill profile (★ strong, · weak markers)
- Current tier card with progress bar to next rank (`completedHere / reqLevels`)
- Three recommendation cards — **comfort** (top-3 skills), **stretch** (one strong + one weak), **reach** (next-tier-up or AREDL)
- Per card: full-width verification video thumbnail, AREDL rank badge, slot + confidence labels, 2–3 sentence reasoning, **beat / tried (slider) / skip / YT** actions
- Auto-refreshes on first visit after completions exist; manual force-refresh button

### Tracker (`/tracker`)
- Full GDDP list grouped by tier (dropdown across all 16 tiers)
- Name search (debounced)
- Per-row: completion checkbox, verification thumbnail, name (strikethrough when beaten), progress column (`beaten` / `42%` / `—`), AREDL rank, skillset tag chips
- Click any row → shared level detail modal with full skill ratings, attempt slider, **mark beaten**, and YouTube verification link

### Profile (`/profile`)
- Stats cards: total completions, current tier, this-tier progress, total skill points
- Per-tier completion bar list across all 16 tiers (current tier accent-highlighted)
- Recharts line chart of cumulative skill scores across your completion timeline (10 lines, one per skill)

### AREDL Browser (`/aredl`)
- All 1,436 AREDL extreme demons paginated and sorted by rank
- Per-row: rank, thumbnail, name, tags, status (beaten / N% / —)
- Click any row → same detail modal as Tracker

## Tech stack

| Layer       | Choice                                                | Why                                                                          |
|-------------|-------------------------------------------------------|------------------------------------------------------------------------------|
| Frontend    | React 18 + TypeScript + Vite + Tailwind + Recharts    | Fast HMR, typed end-to-end with the API DTOs, charts built-in                |
| API         | ASP.NET Core 8 + EF Core + JWT + BCrypt               | Typed entity graph, fast Postgres via Npgsql, batteries-included auth        |
| AI service  | FastAPI + asyncpg + Anthropic SDK + Pydantic          | Async-first, matches Claude SDK's idioms, shared schema with C#              |
| DB          | Postgres 16                                           | Real production-grade DB; the schema is intentionally normalized             |
| Auth        | email + password → JWT (HS256)                        | Discord OAuth in v2 (GDDP itself is Discord-linked, unlocks completion sync) |
| Tests       | xUnit (C#, EF InMemory) + pytest + Vitest             | Fast, isolated, all three pass without a live DB connection in their suites  |

## Quickstart

### Prerequisites
- Postgres 16 (Windows installer, Docker, or any managed Postgres)
- .NET 8 SDK
- Python 3.12+
- Node 20+

### 1. Seed the database

```powershell
# create db (using your locally-installed Postgres)
$env:PGPASSWORD = "postgres"
psql -h 127.0.0.1 -U postgres -c "CREATE DATABASE gdcoach"
psql -h 127.0.0.1 -U postgres -d gdcoach -f db/init.sql

# run the seeder
python -m pip install -r scripts/requirements.txt
$env:DATABASE_URL = "postgresql://postgres:postgres@localhost:5432/gdcoach"
python scripts/seed_levels.py
```

Expected output (acceptance bar from spec §12):
```
main tiers            16     (expected 16)
skillsets             62
levels total          2070   (1010 GDDP-rated + 1436 AREDL-listed)
level_skill_ratings   10100  (= 1010 × 10 skill axes)
```

### 2. Start the AI service (stub mode, no API key needed)

```powershell
cd ai
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
$env:DATABASE_URL = "postgresql://postgres:postgres@localhost:5432/gdcoach"
.\.venv\Scripts\python.exe -m uvicorn main:app --port 8001
# → http://localhost:8001/health  {"status":"ok","mode":"stub"}
```

### 3. Start the C# API

```powershell
cd api
$env:DATABASE_URL  = "postgresql://postgres:postgres@localhost:5432/gdcoach"
$env:JWT_SECRET    = "change-me-please-change-me"
$env:AI_SERVICE_URL = "http://localhost:8001"
dotnet run --urls "http://localhost:5189"
# → http://localhost:5189/health  {"status":"ok","levels":2070,"mainTiers":16}
```

### 4. Start the frontend

```powershell
cd frontend
npm install
npm run dev
# → http://localhost:5173
```

### 5. (Optional) Live agent

Get an Anthropic API key, drop it in `.env` (gitignored):

```
ANTHROPIC_API_KEY=sk-ant-...
ANTHROPIC_MODEL=claude-sonnet-4-6
```

Restart the AI service. `/health` will report `"mode": "live"` and the agent will run the real Claude tool-use loop instead of the stub fallback.

## Project structure

```
gd-coach/
├── docker-compose.yml          # 5-service compose: db, seed, ai, api, frontend
├── gd.sln                      # VS solution (api + Tests)
├── .env.example                # template (no real secrets)
│
├── db/init.sql                 # canonical schema; loaded by Postgres entrypoint
├── scripts/
│   ├── seed_levels.py          # one-shot + daily refresh seeder
│   └── install-precommit.sh    # secret-leak prevention hook installer
│
├── api/                        # ASP.NET Core 8
│   ├── Controllers/            # Auth, Levels, Completions, Attempts, Me, Recommendations, Admin, Health
│   ├── Data/
│   │   ├── AppDbContext.cs     # EF mapping (snake_case ↔ PascalCase)
│   │   └── Entities/           # 13 entities
│   ├── Services/
│   │   ├── SkillProfileService.cs        # profile + tier walk
│   │   ├── CandidateService.cs           # 5-deep shortlist per slot
│   │   ├── RecommendationOrchestrator.cs # shortlist → AI → persist
│   │   ├── RecommendationClient.cs       # typed HttpClient to ai/
│   │   └── AredlClient.cs                # typed HttpClient to api.aredl.net
│   ├── Auth/                   # JWT issuance + claims helper
│   ├── Tests/                  # 6 xUnit tests against EF InMemory
│   ├── Dockerfile
│   └── Program.cs
│
├── ai/                         # FastAPI
│   ├── main.py                 # POST /agent/recommend
│   ├── agent.py                # Claude tool-use loop + stub fallback
│   ├── tools.py                # 4 read tools + submit_recommendations
│   ├── schemas.py              # Pydantic types (camelCase aliased)
│   ├── db.py                   # asyncpg pool
│   ├── tests/                  # 1 pytest against real DB
│   └── Dockerfile
│
└── frontend/                   # Vite + React + TS
    ├── src/
    │   ├── pages/              # Dashboard, Tracker, Profile, Aredl, Login, Register
    │   ├── components/         # Layout, ProtectedRoute, SkillRadar, RecCard,
    │   │                       # Modal, LevelDetailModal
    │   └── lib/                # api client, auth context, types
    ├── nginx.conf              # SPA + /api proxy for the Docker frontend image
    └── Dockerfile
```

## The recommender

### Skill profile (deterministic)

```
raw_score[skill]   = Σ_{L ∈ completions} level_skill_ratings[L, skill]    # 0..3 per L
profile[skill]     = 100 × (raw_score[skill] − min) / (max − min + ε)     # normalize 0..100
strong_skills      = top 3 by profile
weak_skills        = bottom 3 by profile
```

This diverges from the original spec's `gddp_xp × weight[L,s]` formula because GDDP data has **no per-level XP scalar** — `xp` is the 10-dim ratings dict itself. The simplified sum matches what the in-game mod's own recommender does.

### Tier standing (deterministic)

A tier `T` has a `reqLevels` count (e.g. Beginner=13, Obsidian=1). User is at the lowest tier `T` such that `completions_in(T) < reqLevels[T]`. New users default to **Beginner**.

### Candidate generation (deterministic, 5-deep shortlist per slot)

For each slot, score every eligible level `L` against the user's profile `P`:

```
S_strong(L, P) = Σ_{s ∈ top3(P)} rating[L, s] · P[s]
S_weak(L, P)   = Σ_{s ∈ bot3(P)} rating[L, s] · (100 − P[s])
```

| slot      | candidate pool                                 | requirement                                       | rank by             |
|-----------|------------------------------------------------|---------------------------------------------------|---------------------|
| comfort   | current tier                                   | none                                              | `S_strong`          |
| stretch   | tier + 1                                       | ≥1 top-3 skill present AND ≥1 bot-3 skill present | `S_strong + 1.5·S_weak` |
| reach     | tier + 2 (or AREDL rank ≥1000 for Ruby+ users) | dominant skill not in bottom-1                    | `S_strong + 0.5·S_weak` |

**Exclusions** (applied before scoring):
- Levels in `completions`
- Levels in `attempts` with `best_percent ≥ 70` (user is already grinding)
- Levels in `recommendations` with `dismissed = true` within the last 30 days

The AREDL tier-gate is a deviation from the spec: AREDL extreme demons have dense skill ratings and out-score early-tier picks if you union the pools naively. Gating at Ruby (tier ord 9) keeps reach picks sensible for beginners.

## Database schema

13 tables, summarized:

| table                  | purpose                                                                 |
|------------------------|-------------------------------------------------------------------------|
| `tiers`                | 16 main tiers + legacy/bonus/monthly (109 total)                        |
| `skillsets`            | 62 skill keys with display name + type (gamemode / misc / etc.)         |
| `levels`               | 2070 levels (1010 GDDP, 1423 AREDL, 363 overlap). Includes `thumbnail_url` derived from AREDL verification |
| `tier_levels`          | many-to-many tier ↔ level membership                                    |
| `level_skill_ratings`  | 10 ratings (0..3) per level — the recommender input                     |
| `level_tags`           | per-level categorical tags (e.g. `nerve-control`, `high-cps`)           |
| `users`                | email + bcrypt + optional `gd_username`/`discord_id`                    |
| `completions`          | one row per beaten level, with `acted_on` flag for rec invalidation     |
| `attempts`             | upsert: per-level best%, attempt_count, last_tried_at                   |
| `recommendations`      | 3 rows per active set; `slot`, `confidence`, agent-written reasoning    |
| `skill_snapshots`      | daily history (reserved; series is synthesized on-the-fly in v1)        |
| `llm_calls`            | per-agent-call observability (model, tokens, latency, error, summary)   |

The canonical schema is [`db/init.sql`](db/init.sql). Loaded by the Postgres container's entrypoint on first start; can be applied to a non-Docker Postgres with `psql -f db/init.sql`.

## API reference

All endpoints below are under `http://localhost:5189` (or `/api/*` through the Vite dev proxy). Auth-required endpoints expect `Authorization: Bearer <jwt>`.

### Auth (public)
| method | path             | body                              | returns                                  |
|--------|------------------|-----------------------------------|------------------------------------------|
| POST   | `/auth/register` | `{email, password}`               | `{userId, email, token}`                 |
| POST   | `/auth/login`    | `{email, password}`               | `{userId, email, token}`                 |

### Levels (public)
| method | path                  | query                                                     |
|--------|-----------------------|-----------------------------------------------------------|
| GET    | `/levels`             | `tier`, `skill`, `source`, `q`, `page`, `perPage` (≤200) |
| GET    | `/levels/{id}`        | side-fetches AREDL verifications + persists `thumbnail_url` |

### Tracking
| method | path                            | body                          |
|--------|---------------------------------|-------------------------------|
| POST   | `/completions`                  | `{gdLevelId}`                 |
| DELETE | `/completions/{id}`             |                               |
| GET    | `/completions`                  |                               |
| POST   | `/attempts`                     | `{gdLevelId, bestPercent}`    |
| GET    | `/attempts`                     |                               |

### User-scoped views
| method | path                              | returns                                                  |
|--------|-----------------------------------|----------------------------------------------------------|
| GET    | `/users/me/profile`               | skill profile + current tier + xp-to-next                |
| GET    | `/users/me/candidates`            | preview of the deterministic shortlist                   |
| GET    | `/users/me/snapshot-history`      | cumulative skill series across completions               |
| GET    | `/users/me/tier-breakdown`        | per-tier completion counts                               |

### Recommendations
| method | path                                | description                                            |
|--------|-------------------------------------|--------------------------------------------------------|
| GET    | `/recommendations/current`          | current active set (≤3 picks within 24h)               |
| POST   | `/recommendations/refresh?force=`   | cache-aware refresh; runs the agent if no fresh set    |
| POST   | `/recommendations/{id}/dismiss`     | mark a pick dismissed (excludes for 30 days)           |

### Admin (dev)
| method | path                                       | description                                           |
|--------|--------------------------------------------|-------------------------------------------------------|
| POST   | `/admin/backfill-thumbnails?limit=N`       | populate `thumbnail_url` for AREDL levels in batches  |

## The Claude agent loop

Endpoint: `POST http://localhost:8001/agent/recommend`

Input: `{ user: UserContext, shortlists: { comfort: [...], stretch: [...], reach: [...] } }`

The C# orchestrator builds this payload from `SkillProfileService` + `CandidateService` and sends it via a typed `HttpClient`. The Python side runs (in live mode):

```python
while turn < 8:
    resp = await claude.messages.create(
        model=ANTHROPIC_MODEL,
        system=SYSTEM_PROMPT,
        tools=TOOLS,
        messages=messages,
        max_tokens=2048,
    )
    if resp.stop_reason != "tool_use": break

    for block in resp.content:
        if block.name == "submit_recommendations":
            return RecommendResponse.model_validate(block.input)
        if block.name == "search_levels":
            if (search_calls := search_calls + 1) > 2:
                tool_results.append({"error": "search_quota_exhausted"})
                continue
        result = await call_tool(block.name, block.input)
        tool_results.append({"type": "tool_result", "tool_use_id": block.id, "content": result})

    messages.append({"role": "assistant", "content": resp.content})
    messages.append({"role": "user",      "content": tool_results})
```

**Tools exposed:**
- `get_user_profile(user_id)` — recent completions + recently-dismissed levels (the agent re-checks dismissals before picking)
- `get_level_details(level_id)` — full 10-skill ratings + tags + AREDL info
- `search_levels(tier?, requires_skills?, excludes_skills?, ...)` — capped at 2 calls per request via runtime quota
- `get_aredl_neighbors(rank, window)` — adjacent AREDL ranks
- `submit_recommendations(comfort, stretch, reach)` — terminal tool; output is validated against a Pydantic `RecommendResponse`

If `ANTHROPIC_API_KEY` is unset, the loop is skipped entirely — `_stub_agent` picks the top `finalScore` candidate per slot, writes templated reasoning, and logs to `llm_calls` with `model="stub"`. Every code path writes to `llm_calls` so observability stays consistent across stub and live.

## Testing

| suite   | command                                | what it covers                                                          |
|---------|----------------------------------------|-------------------------------------------------------------------------|
| xUnit   | `dotnet test` (from `api/Tests/`)      | `SkillProfileService` + `CandidateService` over EF InMemory; 6 tests    |
| pytest  | `pytest -q` (from `ai/`)               | Stub agent picks top candidate, logs to `llm_calls`                     |
| Vitest  | `npm test` (from `frontend/`)          | `RecCard` render + click handlers + attempt-slider flow; 4 tests        |

End-to-end smoke scripts live in [`_research/`](_research/):
- `smoke_test.py` — login → 10 completions → profile → shortlist
- `smoke_recommendations.py` — 7-check flow: empty → refresh → cache hit → force refresh → dismiss → completion-hook
- `smoke_ai.py` — proxies a real shortlist through the C# API to the FastAPI agent
- `smoke_frontend.py` — exercises the Vite proxy path end-to-end

## Docker deployment

```powershell
cp .env.example .env
# fill in JWT_SECRET (required) and ANTHROPIC_API_KEY (optional)
docker compose up --build
```

Services come up in dependency order: `db` (healthcheck-gated) → `seed` (one-shot) → `ai` + `api` → `frontend`. The frontend container serves the built SPA via nginx and proxies `/api/*` to the api service over the compose network.

Ports:
- 5432: Postgres
- 5189: api
- 8001: ai (mapped from container :8000)
- 8080: frontend (nginx)

## Data sources

- **GDDP**: pulled from [Minemaker0430/gddp-mod-database](https://github.com/Minemaker0430/gddp-mod-database) (`main-list.json`, 357 KB). This is the same data the in-game GDDP Integration mod uses, kept current independently of the mod release cycle.
- **AREDL**: public REST API at `https://api.aredl.net/v2/api`. The list endpoint returns 1,436 extreme demons sorted by position; the detail endpoint returns verifications including YouTube video URLs (used here to derive level thumbnails).

Both are free, fetched fresh by the seeder, and cached locally in Postgres.

## Discrepancies from the original spec

The original build prompt assumed a schema that didn't match the actual GDDP data. The discrepancies are documented in [_research/VERIFICATION.md](_research/VERIFICATION.md) and summarized:

- **D1** — no per-level XP scalar in GDDP. Profile uses summed 0..3 ratings directly.
- **D2** — tier progression is by completion count (`reqLevels`), not XP threshold.
- **D3** — real numeric skill axes are 10 keys, not the spec's 15. `straight_fly` / `tight_spaces` / `slow_paced` don't exist; `cube` / `ball` / `ufo` / `robot` / `spider` are categorical only.
- **D5** — reach AREDL threshold widened from rank≥150 to rank≥1000, gated to Ruby+ users (tier ord 9).
- **D6** — AREDL tag vocabulary is Title Case, GDDP is camelCase. Treated as separate vocabularies.
- **D8** — Postgres ENUMs (`rec_slot`, `rec_confidence`) replaced with `TEXT NOT NULL CHECK (... IN (...))` because EF's default value converter doesn't emit the `::enum_type` cast that Postgres requires.

## Roadmap

- [ ] Live Claude verification with real API key (currently stub-tested only)
- [ ] GitHub Actions CI: lint + test + Docker build on PR
- [ ] Discord OAuth so completions sync from the in-game mod
- [ ] Daily `skill_snapshots` background job (currently synthesized on demand)
- [ ] Public read-only profile pages

## Acknowledgments

- **GDDP** and the [GDDP Integration mod](https://github.com/Minemaker0430/GDDPIntegration) by Minemaker0430 — the source of truth for level / tier / skill data.
- **AREDL** — the All Rated Extreme Demons List API.
- Built with [Claude Code](https://claude.com/claude-code).

