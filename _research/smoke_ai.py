"""End-to-end smoke test: C# API -> FastAPI agent.

Logs in to the C# API, pulls the user's deterministic shortlist, hands it to
the FastAPI agent, prints the picks. Assumes both services are running
(api on 5189, ai on 8001) and ANTHROPIC_API_KEY is unset (stub mode).
"""
import sys

import requests

API = "http://localhost:5189"
AI  = "http://localhost:8001"


def main() -> int:
    # Health.
    h = requests.get(f"{AI}/health", timeout=5).json()
    print(f"[ai] mode={h['mode']} model={h['model']}")

    # Login.
    tok = requests.post(f"{API}/auth/login",
                        json={"email": "nate@test.local", "password": "hunter2hunter2"},
                        timeout=10).json()["token"]
    h = {"Authorization": f"Bearer {tok}"}

    # Profile + candidates (same data /users/me/profile + /users/me/candidates expose).
    profile   = requests.get(f"{API}/users/me/profile",     headers=h, timeout=10).json()
    shortlist = requests.get(f"{API}/users/me/candidates",  headers=h, timeout=10).json()
    print(f"[api] tier={profile['tier']['current']}  completions={profile['completionCount']}")

    # Map C# response -> RecommendRequest payload.
    payload = {
        "user": {
            "userId":          1,
            "tier":            profile["tier"]["current"],
            "profile":         profile["skills"],
            "strongSkills":    profile["strongSkills"],
            "weakSkills":      profile["weakSkills"],
            "completionCount": profile["completionCount"],
        },
        "shortlists": {
            "comfort": shortlist["comfort"],
            "stretch": shortlist["stretch"],
            "reach":   shortlist["reach"],
        },
    }

    resp = requests.post(f"{AI}/agent/recommend", json=payload, timeout=30)
    resp.raise_for_status()
    out = resp.json()

    print(f"\n--- agent response (stub={out['stub']}  llmCallId={out['llmCallId']}) ---")
    for slot in ("comfort", "stretch", "reach"):
        pick = out.get(slot)
        if not pick:
            print(f"  [{slot}] (none)")
            continue
        print(f"  [{slot}] level_id={pick['levelId']}  confidence={pick['confidence']}")
        print(f"          {pick['reasoning']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
