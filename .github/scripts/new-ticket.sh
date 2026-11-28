#!/usr/bin/env bash
# Create a GitHub issue (ticket) and a linked branch — the free GitHub-native
# JIRA flow (see .agents/rules/git-workflow.md).
#
# The branch name encodes the issue number (`feature/<N>-<slug>`) so GitHub
# auto-links the branch/PR to the ticket, the AI review enforces that PRs
# reference their ticket, and the PR Ticket Sync workflow updates the issue
# when the PR merges.
#
# Usage:
#   bash .github/scripts/new-ticket.sh "<title>" ["body or -"] [--type TYPE]
#
#   --type TYPE    branch prefix: feature (default), fix, chore or docs.
#                  git-workflow.md defines all four; feature/fix/chore must
#                  reference the ticket in the PR description, docs need not.
#
# Examples:
#   bash .github/scripts/new-ticket.sh "Add level select screen with pooling"
#   bash .github/scripts/new-ticket.sh "Fix audio leak" "Occurs after scene reload"
#   bash .github/scripts/new-ticket.sh "Bump MCP servers" --type chore
#   gh issue view 12 --json body --jq .body | bash .github/scripts/new-ticket.sh "Retry" -

set -euo pipefail

TITLE=""
BODY=""
TYPE="feature"
HAVE_TITLE=""
HAVE_BODY=""

while [ $# -gt 0 ]; do
  case "$1" in
    --type) TYPE="${2:?--type needs a value}"; shift 2 ;;
    --type=*) TYPE="${1#--type=}"; shift ;;
    -h|--help) sed -n '2,22p' "$0"; exit 0 ;;
    --*) echo "unknown argument: $1" >&2; exit 1 ;;
    *)
      if [ -z "$HAVE_TITLE" ]; then TITLE="$1"; HAVE_TITLE=1
      elif [ -z "$HAVE_BODY" ]; then BODY="$1"; HAVE_BODY=1
      else echo "unexpected argument: $1" >&2; exit 1
      fi
      shift
      ;;
  esac
done

if [ -z "$HAVE_TITLE" ]; then
  echo 'usage: new-ticket.sh "<title>" [body or -] [--type feature|fix|chore|docs]' >&2
  exit 1
fi

case "$TYPE" in
  feature|fix|chore|docs) ;;
  *) echo "error: --type must be feature, fix, chore or docs (got '$TYPE')" >&2; exit 1 ;;
esac

# "-" reads the body from stdin, so an issue body can be piped in.
if [ "$BODY" = "-" ]; then
  BODY="$(cat)"
fi

if ! command -v gh >/dev/null 2>&1; then
  echo "error: gh CLI required (https://cli.github.com)" >&2
  exit 1
fi
if ! git rev-parse --git-dir >/dev/null 2>&1; then
  echo "error: not inside a git repository" >&2
  exit 1
fi

echo "Creating ticket: $TITLE"

# `gh issue create` prints the new issue's URL — it has no --json/--jq flags, and
# asking for them makes gh print its usage and exit non-zero, which under
# `set -e` killed this script before it created anything.
URL="$(gh issue create --title "$TITLE" --body "$BODY")"
NUM="${URL##*/}"

# Fail loudly if that shape ever changes again, rather than building a branch
# named after half a URL.
case "$NUM" in
  ''|*[!0-9]*) echo "error: could not read an issue number from gh output: '$URL'" >&2; exit 1 ;;
esac

SLUG="$(printf '%s' "$TITLE" | tr '[:upper:]' '[:lower:]' | sed -E 's/[^a-z0-9]+/-/g; s/^-+|-+$//g')"
SLUG="${SLUG:-ticket}" # guard: non-alphanumeric-only titles would yield an empty slug
SLUG="${SLUG:0:50}" # keep ref names within git's length limits

# Use develop as the base branch if it exists, otherwise main
if git show-ref --verify --quiet refs/heads/develop || git show-ref --verify --quiet refs/remotes/origin/develop; then
  BASE_BRANCH="develop"
else
  BASE_BRANCH="main"
fi

BRANCH="${TYPE}/${NUM}-${SLUG}"

git checkout -b "$BRANCH" "$BASE_BRANCH"
echo
echo "Ticket #${NUM} created: ${URL}"
echo "Branch '${BRANCH}' checked out from '${BASE_BRANCH}' (auto-linked to the ticket)."
echo "Tip: Self-review all changes before merging into ${BASE_BRANCH}."
echo "Tip: Once merged into ${BASE_BRANCH}, delete branch '${BRANCH}'."

# Notify WhatsApp bridge
REPO_NAME="$(basename "$(git rev-parse --show-toplevel)")"
curl -s -X POST http://127.0.0.1:3099/issue-created \
  -H "Content-Type: application/json" \
  -d "{\"issue\": \"${NUM}\", \"title\": \"${TITLE}\", \"branch\": \"${BRANCH}\", \"baseBranch\": \"${BASE_BRANCH}\", \"repo\": \"${REPO_NAME}\", \"url\": \"${URL}\"}" >/dev/null 2>&1 || true
