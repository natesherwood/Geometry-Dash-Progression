"""Smoke the frontend's full stack path: the Vite dev server proxies /api/* to
the C# API. We hit the proxy from the host, exactly as the browser would, to
prove nothing in the chain is broken."""
import sys

import requests

BASE = "http://localhost:5173/api"


def main() -> int:
    # Login -- get JWT
    tok = requests.post(f"{BASE}/auth/login",
                        json={"email": "nate@test.local", "password": "hunter2hunter2"},
                        timeout=10).json()["token"]
    h = {"Authorization": f"Bearer {tok}"}
    print("[1] auth via proxy OK")

    # Profile
    p = requests.get(f"{BASE}/users/me/profile", headers=h, timeout=10).json()
    assert p["tier"]["current"], "expected a tier"
    print(f"[2] /profile via proxy OK (tier={p['tier']['current']}, completions={p['completionCount']})")

    # Levels page
    lp = requests.get(f"{BASE}/levels?tier=beginner&perPage=3", headers=h, timeout=10).json()
    assert lp["total"] >= 25
    print(f"[3] /levels via proxy OK (tier=beginner, total={lp['total']})")

    # Current recs
    cur = requests.get(f"{BASE}/recommendations/current", headers=h, timeout=10).json()
    print(f"[4] /recommendations/current via proxy OK (active={len(cur)})")

    # Force refresh
    forced = requests.post(f"{BASE}/recommendations/refresh?force=true", headers=h, timeout=60).json()
    assert len(forced) == 3
    print(f"[5] /refresh via proxy OK -- 3 picks returned ({forced[0]['slot']}/{forced[1]['slot']}/{forced[2]['slot']})")

    print("\nFRONTEND PROXY PATH CLEAN")
    return 0


if __name__ == "__main__":
    sys.exit(main())
