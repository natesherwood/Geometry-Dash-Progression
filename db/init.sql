-- gdcoach schema. Loaded by Postgres entrypoint on first start of the db container.
-- Diverges from the original build prompt §6 in line with _research/VERIFICATION.md §5:
--   * gddp_xp scalar replaced with difficulty (0..15)
--   * level_skills(weight 0..1) replaced with level_skill_ratings(rating 0..3)
--   * categorical level tags split into level_tags
--   * tier progression by req_levels (completion count), not XP threshold

BEGIN;

------------------------------------------------------------------------
-- catalog: tiers, skillsets, levels
------------------------------------------------------------------------

CREATE TABLE tiers (
    save_id     TEXT PRIMARY KEY,                                  -- e.g. 'beginner', 'obsidian'
    name        TEXT NOT NULL,
    category    TEXT NOT NULL CHECK (category IN ('main','legacy','bonus','monthly')),
    ord         INT  NOT NULL,                                     -- position within category
    req_levels  INT,                                               -- count needed to rank up (main only)
    description TEXT
);

CREATE TABLE skillsets (
    key          TEXT PRIMARY KEY,                                 -- e.g. 'cube', 'timings', 'sp-mocha'
    display_name TEXT NOT NULL,
    type         TEXT NOT NULL CHECK (type IN ('none','gamemode','misc','platformer','special')),
    description  TEXT,
    sprite       TEXT
);

CREATE TABLE levels (
    gd_level_id    BIGINT PRIMARY KEY,                             -- the in-game GD level ID
    name           TEXT NOT NULL,
    difficulty     INT,                                            -- 0..15 (GDDP scale)
    aredl_position INT,                                            -- 1 = hardest extreme demon
    aredl_points   INT,
    aredl_legacy   BOOLEAN NOT NULL DEFAULT FALSE,
    source         TEXT NOT NULL CHECK (source IN ('gddp','aredl','both')),
    thumbnail_url  TEXT,                                           -- derived from AREDL verification video; populated lazily
    updated_at     TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE tier_levels (
    save_id     TEXT   NOT NULL REFERENCES tiers(save_id) ON DELETE CASCADE,
    gd_level_id BIGINT NOT NULL REFERENCES levels(gd_level_id) ON DELETE CASCADE,
    ord         INT    NOT NULL,
    PRIMARY KEY (save_id, gd_level_id)
);

-- 10-dim numeric skill ratings derived from level-data[].xp
-- (chokepoints, duals, fastPaced, cps, memory, nerve, ship, swing, timings, wave)
CREATE TABLE level_skill_ratings (
    gd_level_id BIGINT NOT NULL REFERENCES levels(gd_level_id) ON DELETE CASCADE,
    skill       TEXT   NOT NULL,
    rating      INT    NOT NULL CHECK (rating BETWEEN 0 AND 3),
    PRIMARY KEY (gd_level_id, skill)
);

-- Categorical tags derived from level-data[].skillsets (0..N per level)
CREATE TABLE level_tags (
    gd_level_id BIGINT NOT NULL REFERENCES levels(gd_level_id) ON DELETE CASCADE,
    tag         TEXT   NOT NULL REFERENCES skillsets(key)       ON DELETE CASCADE,
    PRIMARY KEY (gd_level_id, tag)
);

------------------------------------------------------------------------
-- users + tracking
------------------------------------------------------------------------

CREATE TABLE users (
    id            BIGSERIAL PRIMARY KEY,
    email         TEXT UNIQUE NOT NULL,
    password_hash TEXT NOT NULL,
    gd_username   TEXT,
    discord_id    TEXT,
    created_at    TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE completions (
    id           BIGSERIAL PRIMARY KEY,
    user_id      BIGINT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    gd_level_id  BIGINT NOT NULL REFERENCES levels(gd_level_id),
    completed_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    source       TEXT   NOT NULL DEFAULT 'self' CHECK (source IN ('self','import')),
    UNIQUE (user_id, gd_level_id)
);

CREATE TABLE attempts (
    user_id       BIGINT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    gd_level_id   BIGINT NOT NULL REFERENCES levels(gd_level_id),
    best_percent  INT    NOT NULL CHECK (best_percent BETWEEN 0 AND 100),
    attempt_count INT    NOT NULL DEFAULT 1,
    last_tried_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (user_id, gd_level_id)
);

------------------------------------------------------------------------
-- recommendations
------------------------------------------------------------------------

-- slot / confidence stored as TEXT with CHECK constraints rather than Postgres
-- ENUM types. ENUMs require an explicit ::enum cast on insert which EF Core's
-- default value converter does not emit, and migrating ENUM membership later
-- is awkward. CHECK constraints give us the same validation with no friction.
CREATE TABLE recommendations (
    id            BIGSERIAL PRIMARY KEY,
    user_id       BIGINT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    gd_level_id   BIGINT NOT NULL REFERENCES levels(gd_level_id),
    slot          TEXT   NOT NULL CHECK (slot IN ('comfort','stretch','reach')),
    confidence    TEXT   NOT NULL CHECK (confidence IN ('plausible','stretch','aspirational')),
    reasoning     TEXT,
    generated_at  TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    dismissed     BOOLEAN NOT NULL DEFAULT FALSE,
    acted_on      BOOLEAN NOT NULL DEFAULT FALSE
);

CREATE TABLE skill_snapshots (
    user_id       BIGINT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    snapshot_date DATE   NOT NULL,
    skill         TEXT   NOT NULL,
    score         NUMERIC(5,2) NOT NULL,
    PRIMARY KEY (user_id, snapshot_date, skill)
);

------------------------------------------------------------------------
-- observability
------------------------------------------------------------------------

CREATE TABLE llm_calls (
    id                BIGSERIAL PRIMARY KEY,
    user_id           BIGINT,
    purpose           TEXT NOT NULL,
    model             TEXT NOT NULL,
    input_tokens      INT  NOT NULL DEFAULT 0,
    output_tokens     INT  NOT NULL DEFAULT 0,
    latency_ms        INT,
    request_summary   TEXT,
    response_summary  TEXT,
    error             TEXT,
    created_at        TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

------------------------------------------------------------------------
-- indexes
------------------------------------------------------------------------

CREATE INDEX idx_completions_user_completed     ON completions      (user_id, completed_at);
CREATE INDEX idx_recommendations_user_dismissed ON recommendations  (user_id, dismissed);
CREATE INDEX idx_tier_levels_save_id            ON tier_levels      (save_id);
CREATE INDEX idx_levels_aredl_position          ON levels           (aredl_position);
CREATE INDEX idx_levels_source                  ON levels           (source);
CREATE INDEX idx_level_skill_ratings_skill      ON level_skill_ratings (skill);

COMMIT;
