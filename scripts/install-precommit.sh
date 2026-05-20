#!/usr/bin/env bash
# One-shot installer. Run once from the repo root:
#   bash scripts/install-precommit.sh
#
# The hook itself lives in .git/hooks/pre-commit and blocks any commit whose
# staged diff contains an obvious API-key shape. Belt-and-suspenders on top
# of .gitignore; protects against accidentally `git add`-ing a .env or pasting
# a key inside a source file.
set -euo pipefail

ROOT="$(git rev-parse --show-toplevel)"
HOOK="$ROOT/.git/hooks/pre-commit"

cat > "$HOOK" <<'HOOK_EOF'
#!/usr/bin/env bash
# Block commits that contain anything that looks like a live API key.
set -euo pipefail

# Only inspect added/changed lines (no leading + means already in history).
diff="$(git diff --cached -U0 --no-color | grep -E '^\+' | grep -vE '^\+\+\+' || true)"

# Patterns:
#   sk-ant-...        Anthropic
#   sk-...            OpenAI (sk-proj-... and sk-...)
#   AKIA...           AWS access key id
#   ghp_/gho_/ghs_    GitHub PATs
#   xox[abps]-        Slack
PATTERN='(sk-ant-[A-Za-z0-9_\-]{20,})|(sk-(proj-)?[A-Za-z0-9_\-]{20,})|(AKIA[0-9A-Z]{16})|(gh[posu]_[A-Za-z0-9]{30,})|(xox[abps]-[A-Za-z0-9-]{10,})'

if echo "$diff" | grep -EqI "$PATTERN"; then
  echo
  echo "==========================================================="
  echo "  BLOCKED: looks like an API key in your staged diff."
  echo "  Offending lines:"
  echo "$diff" | grep -EI "$PATTERN" | sed 's/^/      /'
  echo
  echo "  If this is a false positive, bypass with: git commit --no-verify"
  echo "==========================================================="
  exit 1
fi
HOOK_EOF

chmod +x "$HOOK"
echo "Installed pre-commit hook at $HOOK"
