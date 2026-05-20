# §15 Data Source Verification Report

Status: complete. The spec's §15 checklist boxes are all checked, **but several discrepancies with §6 (DB schema) and §7 (recommender) need decisions before writing code.**

---

## 1. GDDP — data location

The mod does **not** bundle data. It pulls one JSON from a sibling repo:

- **Primary URL:** `https://raw.githubusercontent.com/Minemaker0430/gddp-mod-database/main/main-list.json` (357 KB)
- **Dev/staging URL** (not for us): `https://api.github.com/repos/Minemaker0430/gddp-mod-dev-data/contents/list.json`

Reference in mod source: `src/menus/DPLayer.cpp:101`. Recommender reference: `src/RecommendedUtils.cpp` reads `data["main"]` and `data["level-data"]`.

`skill-badges.json` in the same repo is a strict subset of the data already inside `main-list.json` under the `skillset-data` key — **ignore it**, just use `main-list.json`.

## 2. GDDP — `main-list.json` schema (verified by parsing)

Top-level keys (8):

| Key | Type | Size | Purpose |
|---|---|---|---|
| `main` | list[obj] | 16 | The 16 tier definitions (Beginner → Obsidian) |
| `legacy` | list[obj] | 13 | Older tier groupings (moved levels) |
| `bonus` | list[obj] | 28 | Bonus packs |
| `monthly` | list[obj] | 52 | Monthly challenge packs |
| `level-data` | dict[gd_level_id → obj] | **1010 levels** | Per-level metadata + skill ratings |
| `skillset-data` | dict[key → obj] | 62 | Skillset taxonomy + display info |
| `medals` | dict | 2 | Overall ranks (ADEPT/PROFESSIONAL/MASTER/GRANDMASTER/GODMASTER) |
| `database-version` | int | — | DB version counter |

### Tier object (`main[i]`)

```json
{
  "name": "Beginner",
  "description": "...",
  "sprite": "DP_Beginner",
  "plusSprite": "DP_BeginnerPlus",
  "saveID": "beginner",
  "levelIDs": [65765662, 3543219, ...],
  "reqLevels": 13,
  "textEffects": {...}
}
```

### Full 16-tier ground truth (order matches spec §3 exactly)

| # | name | saveID | levels | reqLevels |
|---|---|---|---|---|
| 1 | Beginner | beginner | 30 | 13 |
| 2 | Bronze | bronze | 30 | 12 |
| 3 | Silver | silver | 30 | 11 |
| 4 | Gold | gold | 30 | 10 |
| 5 | Amber | amber | 25 | 9 |
| 6 | Platinum | platinum | 25 | 8 |
| 7 | Sapphire | sapphire | 25 | 7 |
| 8 | Jade | jade | 25 | 6 |
| 9 | Emerald | emerald | 25 | 6 |
| 10 | Ruby | ruby | 25 | 5 |
| 11 | Diamond | diamond | 25 | 4 |
| 12 | Pearl | pearl | 25 | 3 |
| 13 | Onyx | onyx | 25 | 3 |
| 14 | Amethyst | amethyst | 20 | 2 |
| 15 | Azurite | azurite | 10 | 1 |
| 16 | Obsidian | obsidian | 10 | 1 |

Total in main tiers: **385 levels**. `level-data` has metadata on **1010 levels** total (main + legacy + bonus + monthly). Either count clears the spec §12 acceptance bar of ≥500.

### Level object (`level-data[gd_level_id]`)

```json
{
  "name": "iS",
  "difficulty": 0,
  "skillsets": ["overall"],
  "xp": {
    "chokepoints": 0, "duals": 0, "fastPaced": 0, "cps": 0,
    "memory": 1,     "nerve": 0, "ship": 1,     "swing": 0,
    "timings": 2,    "wave": 1
  },
  "startpos-copy": 89978843
}
```

- `difficulty`: int 0–15 (correlates with GD's Easy Demon → Extreme Demon scale)
- `skillsets`: a short categorical tag list per level — see §3 below
- `xp`: a 10-dimension numeric rating dict, values 0–3 (0 = absent, 3 = above-average emphasis). **Despite the name "xp", this is not a level XP scalar — it's per-skill weights.**

### Skillset taxonomy (`skillset-data`, 62 entries)

Each entry: `{display-name, type, description, sprite}`. Type values:

| type | count | examples |
|---|---|---|
| `none` | 2 | `unknown`, `overall` |
| `gamemode` | 9 | `cube, ship, ball, ufo, wave, robot, spider, swing, swing-legacy` |
| `misc` | 14 | `duals, speed-changes, nerve-control, memory, fast-paced, gm-changes, timings, learny, flow, moving-gp, high-cps, 2p, chokepoints, awkward` |
| `platformer` | 2 | `plat-momentum, plat-gimmicky` |
| `special` | 35 | `sp-mocha, sp-iron, sp-cyclo, ...` — creator-name flavor tags, **filter out for recommender** |

Top categorical tag usage on levels (top 10): `timings (200), wave (163), overall (139), ship (121), nerve-control (107), memory (103), fast-paced (99), duals (60), learny (41), high-cps (32)`.

---

## 3. AREDL — endpoints + shape (verified by real HTTP)

- **Base URL:** `https://api.aredl.net/v2/api` (spec §4 said `/v2`; the `/api` segment is required)
- **List:** `GET /aredl/levels?exclude_legacy=true` → flat array, sorted by `position` (1 = hardest). **1436 levels** returned. Response size ~670 KB. No pagination on this endpoint.
- **Level detail:** `GET /aredl/levels/{level_id}` where `level_id` accepts either the AREDL UUID or the GD level ID. Returns a `ResolvedLevel`.
- **Records (skip for v1):** `GET /aredl/levels/{level_id}/records`

### AREDL level object (from real response)

```json
{
  "id": "f9158d5d-ecda-414c-a507-b8eb99d4d99f",
  "name": "Thinking Space II",
  "position": 1,
  "publisher_id": "5f09095d-...",
  "points": 5000,
  "legacy": false,
  "level_id": 119544028,
  "two_player": false,
  "tags": ["2.2", "Long", "Timings", "Chokepoints", "Nerve Control", "Ship", "Wave"],
  "description": "...",
  "song": 489111,
  "edel_enjoyment": 42.5,
  "is_edel_pending": true,
  "gddl_tier": ...,
  "nlw_tier": ...
}
```

- `position` is what spec calls `aredl_rank`.
- `points` is a continuous difficulty score (5000 at rank 1 → 10 at rank 1436), more useful than rank for sorting.
- `tags` is a free-form list mixing version strings ("2.2"), length, and skill names. **Skill names are Title Case** ("Fast-Paced", "Timings") while GDDP uses camelCase / lowercase ("fastPaced", "timings") — a normalization map is needed if we want to cross-reference.

---

## 4. Discrepancies vs. the spec — **decisions needed before coding**

### D1. No per-level XP scalar (`gddp_xp`)

**Spec §6 + §7a** assume each level has a single XP value and weighted skills, computing skill profile as:
```
raw_score[skill] = Σ_levels_completed (xp[level] × weight[level, skill])
```

**Reality:** there is no `xp[level]` scalar. The `xp` field on each level *is* a 10-skill rating dict. We have three paths:

- **D1a (simplest):** Drop the scalar multiplier. `raw_score[skill] = Σ_levels_completed xp[level][skill]`. This is exactly what the in-game mod's recommender does. ✅ Recommended.
- **D1b:** Use `difficulty` (0–15) as a synthetic per-level XP. `raw_score[skill] = Σ difficulty[L] × (xp[L][skill] / 3)`. Gives later tiers more weight per completion.
- **D1c:** Use tier index as XP. Crude but symmetric across tiers.

### D2. Tier progression is by completion count, not XP

**Spec §7b:** "User is at tier T if cumulative XP earned ≥ GDDP's threshold for T."

**Reality:** each tier has `reqLevels` = number of levels in that tier the player must beat to rank up. There is no XP threshold. Rewrite §7b as:

> User is at tier `T` if they've beaten ≥ `reqLevels[T]` levels in tier `T` **and** in every tier below `T`.

(Open question: does GDDP require *consecutive* tier completion, or can you skip? The mod data implies sequential; confirm later if it matters.)

### D3. Skill dimensions don't match the spec's taxonomy

**Spec §3:**
- Gamemodes: `cube, ship, ball, ufo, wave, robot, spider, swing` (8)
- Styles: `dual, memory, timing, straight_fly, tight_spaces, fast_paced, slow_paced` (7)

**Reality:**
- Per-level **numeric** dimensions (the 10 keys of `xp`): `chokepoints, duals, fastPaced, cps, memory, nerve, ship, swing, timings, wave`. **Only `ship, swing, wave` overlap with spec gamemodes.** `cube, ball, ufo, robot, spider` have no per-level numeric weight.
- Per-level **categorical** tags (`skillsets` field): use the 62-entry taxonomy. Spec's `straight_fly`, `tight_spaces`, `slow_paced` simply **do not exist** in GDDP data.

**Recommendation:** redesign the schema around real data.

- Use the 10 keys from `xp` as the primary skill profile axes (this is the recommender input).
- Optionally store the categorical `skillsets` tags as a side table for filtering / display.
- Drop spec's `straight_fly`, `tight_spaces`, `slow_paced` — they aren't represented.
- The 5 missing gamemodes (`cube, ball, ufo, robot, spider`) are categorical only; if we want them in the radar, derive presence from the `skillsets` tag list with weight 1.0 when present.

### D4. AREDL base URL

Spec §4 wrote `https://api.aredl.net/v2/docs` and implied `/v2` as base. Correct base is `/v2/api`. Minor.

### D5. Reach-pick threshold (`aredl_rank ≥ 150`)

Spec §7c picks reach candidates from AREDL with `rank ≥ 150` (out of 1436). Rank 150 is "Cold Sweat", still extreme. With the full 1436-level list, the "easier end of AREDL" is more like rank 1000+. Recommend bumping the threshold or making it tier-relative (e.g., `rank ≥ 1000` for early GDDP tiers; only top GDDP tiers should ever see AREDL ranks 100–500).

### D6. AREDL tag normalization

AREDL `tags` use Title Case, GDDP uses camelCase. Need a small mapping table:
```
"Fast-Paced" → "fastPaced", "Nerve Control" → "nerve-control",
"High CPS"   → "high-cps",  "Timings"       → "timings", ...
```
Only needed if the reach slot's reasoning wants to reference shared skills.

---

## 5. Updated schema sketch (for §6)

```sql
levels(
  id, gd_level_id PK, name,
  gddp_tier NULL, gddp_difficulty NULL,        -- 0–15, replaces gddp_xp scalar
  aredl_position NULL, aredl_points NULL,       -- both nullable
  source ENUM('gddp', 'aredl', 'both')
)

level_skill_ratings(level_id, skill, rating)   -- the 10-dim xp dict, values 0-3
level_tags(level_id, tag)                       -- categorical skillsets, from the 62-entry taxonomy
skillsets(key PK, display_name, type, description)  -- seed from skillset-data

tiers(saveID PK, ord, name, req_levels)         -- 16 rows + legacy/bonus/monthly if we want them
tier_levels(tier_saveID, gd_level_id, ord)      -- ordered membership
```

`completions`, `attempts`, `recommendations`, `skill_snapshots`, `llm_calls` unchanged from spec.

---

## 6. Files cached locally

- `_research/GDDPIntegration/` — full mod source clone
- `_research/gddp-mod-database/` — data repo clone (main-list.json, etc.)
- `_research/aredl_levels_sample.json` — AREDL list response snapshot (~670 KB, 1436 levels)

All free, all small, all in `_research/` so they won't pollute the eventual project root.

---

## 7. Recommended next step

Get explicit sign-off on D1a, D2 rewrite, D3 schema redesign, and D5 reach threshold change. Then write `scripts/seed_levels.py` against the **real** schema, not the spec's. Without the sign-off, the seeder + DB migrations + recommender all need to be rewritten when the discrepancies surface later.
