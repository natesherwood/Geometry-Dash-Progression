"""Full /recommendations flow smoke test.

Exercises:
  1. GET /recommendations/current  -> empty on first call
  2. POST /recommendations/refresh -> calls AI service, inserts 3 rec rows
  3. GET /recommendations/current  -> returns the 3 rows (cache hit)
  4. POST /recommendations/refresh -> returns same 3 (still cached)
  5. POST /recommendations/refresh?force=true -> bumps old rows to dismissed,
     inserts a new batch
  6. POST /recommendations/{id}/dismiss -> marks one row dismissed
  7. POST /completions for a recommended level -> marks rec acted_on
  8. GET /recommendations/current  -> reflects the dismissal/acted_on
"""
import sys
import time

import requests

API = "http://localhost:5189"


def jprint(label, x):
    print(f"--- {label} ---")
    if isinstance(x, list):
        for r in x:
            print(f"  {r}")
    else:
        print(f"  {x}")


def main() -> int:
    tok = requests.post(f"{API}/auth/login",
                        json={"email": "nate@test.local", "password": "hunter2hunter2"},
                        timeout=10).json()["token"]
    h = {"Authorization": f"Bearer {tok}"}

    # Clear prior recs by directly dismissing whatever's active (cheap reset).
    cur = requests.get(f"{API}/recommendations/current", headers=h, timeout=10).json()
    for r in cur:
        requests.post(f"{API}/recommendations/{r['id']}/dismiss", headers=h, timeout=10)
    print(f"[reset] dismissed {len(cur)} prior active recs")

    # 1. Empty
    cur = requests.get(f"{API}/recommendations/current", headers=h, timeout=10).json()
    assert cur == [], f"expected empty, got {cur}"
    print("[1] /current empty OK")

    # 2. Refresh -> 3 rows
    t0 = time.time()
    fresh = requests.post(f"{API}/recommendations/refresh", headers=h, timeout=60).json()
    dt = time.time() - t0
    assert len(fresh) == 3, f"expected 3 picks, got {len(fresh)}"
    print(f"[2] /refresh inserted {len(fresh)} picks in {dt:.2f}s (acceptance §12: < 8s)")
    for r in fresh:
        print(f"      slot={r['slot']:7s} conf={r['confidence']:13s} id={r['id']:>4d} "
              f"level={r['gdLevelId']} cache={r['fromCache']}")
        print(f"          {r['reasoning']}")

    # 3. /current returns the 3 rows
    cur = requests.get(f"{API}/recommendations/current", headers=h, timeout=10).json()
    assert len(cur) == 3 and all(r["fromCache"] for r in cur), "expected 3 cached rows"
    print("[3] /current returns the 3 rows (all fromCache=true) OK")

    # 4. Refresh with no force -> same rows
    again = requests.post(f"{API}/recommendations/refresh", headers=h, timeout=10).json()
    assert {r["id"] for r in again} == {r["id"] for r in cur}, "expected same row ids on cache hit"
    assert all(r["fromCache"] for r in again), "expected fromCache=true on cache hit"
    print("[4] /refresh (no force) returns the same row ids -- cache hit OK")

    # 5. Force refresh -> new batch
    forced = requests.post(f"{API}/recommendations/refresh?force=true", headers=h, timeout=60).json()
    assert {r["id"] for r in forced}.isdisjoint({r["id"] for r in cur}), "expected new ids on force"
    assert all(not r["fromCache"] for r in forced), "expected fromCache=false on force"
    print("[5] /refresh?force=true inserted new batch (3 new ids) OK")

    # 6. Dismiss one
    target = forced[0]
    rd = requests.post(f"{API}/recommendations/{target['id']}/dismiss", headers=h, timeout=10)
    assert rd.status_code == 204, f"dismiss returned {rd.status_code}"
    cur = requests.get(f"{API}/recommendations/current", headers=h, timeout=10).json()
    assert target["id"] not in [r["id"] for r in cur], "dismissed row should be gone"
    print(f"[6] /dismiss removed slot={target['slot']} from /current; remaining={len(cur)} OK")

    # 7. Complete a recommended level -> acted_on
    if cur:
        victim = cur[0]
        rc = requests.post(f"{API}/completions", headers=h,
                           json={"gdLevelId": victim["gdLevelId"]}, timeout=10)
        # Could be 200 (new) or 409 (already completed) -- both are fine,
        # but the rec should be acted_on either way (controller marks it).
        cur2 = requests.get(f"{API}/recommendations/current", headers=h, timeout=10).json()
        assert victim["id"] not in [r["id"] for r in cur2], (
            "completing the recommended level should remove it from /current")
        # Clean up so the smoke is re-runnable.
        comps = requests.get(f"{API}/completions", headers=h, timeout=10).json()
        for c in comps:
            if c["gdLevelId"] == victim["gdLevelId"]:
                requests.delete(f"{API}/completions/{c['id']}", headers=h, timeout=10)
        print(f"[7] completing recommended level (id={victim['gdLevelId']}) acted_on'd the rec OK")
    else:
        print("[7] (skipped: no recs left to test completion hook)")

    print("\nALL SMOKE CHECKS PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main())
