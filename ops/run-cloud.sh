set -eu
: "${FIREBASE_PROJECT_ID:?Set the dedicated Firebase project ID}"
export MENU_FEED_URL="https://${FIREBASE_PROJECT_ID}.web.app/today.json"
python3 collect.py
python3 prepare.py
python3 - <<'PY'
import json
from pathlib import Path

feed = json.loads(Path("site/today.json").read_text(encoding="utf8"))
if not any(feed["list"]):
    raise SystemExit("No verified menus today. Skipping publication.")
PY
firebase deploy --only hosting --project "$FIREBASE_PROJECT_ID" --non-interactive
