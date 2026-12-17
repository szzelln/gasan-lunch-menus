"""Run from a cloud scheduler when the public lunch feed is behind."""
import datetime as dt
import json
import os
import urllib.error
import urllib.request
from zoneinfo import ZoneInfo

PAGES = "https://szzelln.github.io/gasan-lunch-menus/today.json"
WORKFLOW = "https://api.github.com/repos/szzelln/gasan-lunch-menus/actions/workflows/menu.yml"
KST = ZoneInfo("Asia/Seoul")


def request(url, token=None, body=None):
    headers = {"User-Agent": "gasan-lunch-backup", "Cache-Control": "no-cache"}
    if token:
        headers.update(Authorization=f"Bearer {token}", Accept="application/vnd.github+json",
                       **{"Content-Type": "application/json", "X-GitHub-Api-Version": "2022-11-28"})
    return urllib.request.urlopen(urllib.request.Request(url, data=body, headers=headers), timeout=15)


def fresh(now):
    try:
        with request(f"{PAGES}?backup={int(now.timestamp())}") as response:
            data = json.load(response)
        if data["date"] != str(now.date()):
            return False
        last = dt.datetime.combine(now.date(), dt.time.fromisoformat(data["checked"]), KST)
        return dt.timedelta(0) <= now - last < dt.timedelta(minutes=30) and any(data["list"])
    except (OSError, ValueError, TypeError, KeyError):
        return False


def run(now, token):
    if not dt.time(9) <= now.time() < dt.time(13, 1) or now.minute not in (0, 30) or fresh(now):
        return "Up to date or outside the collection window"
    with request(f"{WORKFLOW}/runs?status=queued&per_page=1", token) as r:
        if json.load(r)["total_count"]:
            return "A collection is queued"
    with request(f"{WORKFLOW}/runs?status=in_progress&per_page=1", token) as r:
        if json.load(r)["total_count"]:
            return "A collection is running"
    with request(f"{WORKFLOW}/dispatches", token, b'{"ref":"main"}') as r:
        if r.status != 204:
            raise RuntimeError(f"Unexpected GitHub status: {r.status}")
    return "Triggered collection on main"


if __name__ == "__main__":
    print(run(dt.datetime.now(KST), os.environ["GASAN_ACTIONS_TOKEN"]))
