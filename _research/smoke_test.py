"""End-to-end smoke test: login -> mark 10 Beginner levels -> profile -> candidates."""
import json
import sys

import requests

BASE = "http://localhost:5189"

# 10 Beginner-tier level IDs (from the GDDP main-list snapshot).
LEVELS = [65765662, 3543219, 63087691, 9864147, 80433444,
          105383537, 7116121, 75603568, 1360404, 17235008]


def main() -> int:
    # Login (user was created in the earlier session).
    r = requests.post(f"{BASE}/auth/login",
                      json={"email": "nate@test.local", "password": "hunter2hunter2"},
                      timeout=10)
    r.raise_for_status()
    token = r.json()["token"]
    h = {"Authorization": f"Bearer {token}"}
    print(f"[ok] login -> token len={len(token)}")

    # Clear any prior completions so the test is repeatable.
    cur = requests.get(f"{BASE}/completions", headers=h, timeout=10).json()
    for c in cur:
        requests.delete(f"{BASE}/completions/{c['id']}", headers=h, timeout=10)
    print(f"[ok] cleared {len(cur)} prior completions")

    # Mark the 10 Beginner levels complete.
    posted = 0
    for lid in LEVELS:
        r = requests.post(f"{BASE}/completions", headers=h, json={"gdLevelId": lid}, timeout=10)
        if r.status_code == 200:
            posted += 1
        elif r.status_code == 409:
            pass  # already completed in a prior run
        else:
            print(f"[FAIL] complete {lid}: {r.status_code} {r.text}")
            return 1
    print(f"[ok] posted {posted}/{len(LEVELS)} completions")

    # Profile.
    profile = requests.get(f"{BASE}/users/me/profile", headers=h, timeout=10).json()
    print("\n--- /users/me/profile ---")
    print(f"  completions: {profile['completionCount']}")
    print(f"  tier:        {profile['tier']['current']}  "
          f"({profile['tier']['completedHere']}/{profile['tier']['requiredHere']}); "
          f"next={profile['tier']['next']} "
          f"({profile['tier']['completedNext']}/{profile['tier']['requiredNext']})")
    print(f"  strong:      {profile['strongSkills']}")
    print(f"  weak:        {profile['weakSkills']}")
    sk = profile["skills"]
    bars = sorted(sk.items(), key=lambda kv: -kv[1])
    print("  normalized skill profile:")
    for skill, score in bars:
        bar = "#" * int(round(score / 5))
        print(f"    {skill:12s} {score:6.1f}  {bar}")

    # Candidates.
    cands = requests.get(f"{BASE}/users/me/candidates", headers=h, timeout=10).json()
    print("\n--- /users/me/candidates ---")
    for slot in ("comfort", "stretch", "reach"):
        lst = cands.get(slot, [])
        print(f"  [{slot.upper():7s}] {len(lst)} candidates")
        for c in lst[:5]:
            top_skill = max(c["skills"].items(), key=lambda kv: kv[1]) if c["skills"] else (None, 0)
            print(f"    - {c['name'][:30]:30s}  tier={c.get('tier') or 'aredl-' + str(c.get('aredlPosition'))}  "
                  f"diff={c.get('difficulty')}  strong={c['strongScore']:6.1f}  weak={c['weakScore']:6.1f}  "
                  f"final={c['finalScore']:6.1f}  top-skill={top_skill[0]}({top_skill[1]})")

    return 0


if __name__ == "__main__":
    sys.exit(main())
