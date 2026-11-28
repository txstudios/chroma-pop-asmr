#!/usr/bin/env bash
# WhatsApp Studio Reporting
# Sends notifications to the executive producer / WhatsApp bridge.
# Replaces all legacy ntfy publishing with direct WhatsApp reporting.
#
# Usage:
#   bash .github/scripts/notify.sh "<title>" "<description>" [--agent "<agent-name>"]

set -euo pipefail

TITLE="${1:?usage: notify.sh \"<title>\" \"<description>\"}"
shift
MESSAGE="${1:?usage: notify.sh \"<title>\" \"<description>\"}"
shift || true

AGENT="Sheezal"
while [ $# -gt 0 ]; do
  case "$1" in
    --agent) AGENT="${2:-}"; shift 2 ;;
    *) shift ;;
  esac
done

PAYLOAD=$(python3 -c "
import json, sys
data = {
    'message': sys.argv[1] + '\n\n' + sys.argv[2],
    'agent': sys.argv[3]
}
print(json.dumps(data))
" "$TITLE" "$MESSAGE" "$AGENT")

# Send to local WhatsApp bridge daemon (port 3099)
curl -s -X POST http://127.0.0.1:3099/alert \
  -H "Content-Type: application/json" \
  -d "$PAYLOAD" >/dev/null 2>&1 || true
