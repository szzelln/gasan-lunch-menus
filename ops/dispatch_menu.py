"""Run from a cloud scheduler when the public lunch feed is behind."""
import datetime as dt
import json
import os
import urllib.error
import urllib.request
from zoneinfo import ZoneInfo

if __package__:
    from .collection_window import backup_slot
else:
    from collection_window import backup_slot
WORKFLOW = "https://api.github.com/repos/szzelln/gasan-lunch-menus/actions/workflows/menu.yml"
KST = ZoneInfo("Asia/Seoul")


def request(url, token=None, body=None):
    headers = {"User-Agent": "gasan-lunch-backup", "Cache-Control": "no-cache"}
    if token:
        headers.update(Authorization=f"Bearer {token}", Accept="application/vnd.github+json",
                       **{"Content-Type": "application/json", "X-GitHub-Api-Version": "2022-11-28"})
    return urllib.request.urlopen(urllib.request.Request(url, data=body, headers=headers), timeout=15)


def run(now, token):
    if not backup_slot(now):
        return "Outside the collection window"
    with request(f"{WORKFLOW}/runs?branch=main&per_page=20", token) as response:
        runs = json.load(response)["workflow_runs"]
    for job in runs:
        if job["status"] != "completed":
            return "Collection pending"
        started = dt.datetime.fromisoformat(job["created_at"].replace("Z","+00:00"))
        if (job["conclusion"] == "success" and
                dt.timedelta() <= now-started < dt.timedelta(minutes=25)):
            return "Recent run"
    body = json.dumps({"ref":"main","inputs":{"backup_at":now.isoformat()}}).encode()
    with request(f"{WORKFLOW}/dispatches", token, body) as response:
        if response.status not in (200,204):
            raise RuntimeError(f"Unexpected GitHub status: {response.status}")
    return "Triggered collection on main"


if __name__ == "__main__":
    print(run(dt.datetime.now(KST), os.environ["GASAN_ACTIONS_TOKEN"]))
