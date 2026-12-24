"""Run from a cloud scheduler when the public lunch feed is behind."""
import datetime as dt
import json
import os
import urllib.request
from zoneinfo import ZoneInfo

if __package__:
    from .collection_window import backup_slot, permit
else:
    from collection_window import backup_slot, permit
WORKFLOW = "https://api.github.com/repos/szzelln/gasan-lunch-menus/actions/workflows/menu.yml"
KST = ZoneInfo("Asia/Seoul")


def request(url, token=None, body=None):
    headers = {"User-Agent": "gasan-lunch-backup", "Cache-Control": "no-cache"}
    if token:
        headers.update(Authorization=f"Bearer {token}", Accept="application/vnd.github+json",
                       **{"Content-Type": "application/json", "X-GitHub-Api-Version": "2022-11-28"})
    return urllib.request.urlopen(urllib.request.Request(url, data=body, headers=headers), timeout=15)


def read_json(url, token):
    with request(url, token) as response:
        return json.load(response)


def timestamp(value):
    return dt.datetime.fromisoformat(value.replace("Z", "+00:00"))


def collection_status(slot, now, token, current_run=None):
    runs = read_json(f"{WORKFLOW}/runs?branch=main&per_page=30", token)["workflow_runs"]
    pending = False
    delayed = False
    for run in runs:
        if str(run["id"]) == current_run or run["event"] not in ("schedule", "workflow_dispatch"):
            continue
        created = timestamp(run["created_at"])
        if run["status"] != "completed":
            # Inside the workflow, concurrency already serialized it against
            # previous runs. A later queued run must not block this recovery.
            if current_run is None:
                pending |= slot <= created <= now
                delayed |= created < slot
            continue
        if run["conclusion"] != "success" or created > now or timestamp(run["updated_at"]) < slot:
            continue
        jobs = read_json(run["jobs_url"], token)["jobs"]
        for job in jobs:
            finished = {step["name"]: step for step in job["steps"]
                        if step["conclusion"] == "success"}
            collected = finished.get("Collect public menus")
            if (collected and "Prepare Firebase files" in finished
                    and slot <= timestamp(collected["completed_at"]) <= now):
                return "Collection completed for this interval"
    if pending:
        return "Collection pending for this interval"
    if delayed:
        return "Earlier collection is still pending; retry before the recovery window closes"


def run(now, token):
    local = now.astimezone(KST).replace(second=0, microsecond=0)
    slot = next((candidate for delay in range(5, 15)
                 if backup_slot(candidate := local - dt.timedelta(minutes=delay))), None)
    if slot is None or not permit(now, "", "workflow_dispatch", slot.isoformat()):
        return "Outside the recovery window"
    status = collection_status(slot, now, token)
    if status:
        return status
    body = json.dumps({"ref": "main", "inputs": {"backup_at": slot.isoformat()}}).encode()
    with request(f"{WORKFLOW}/dispatches", token, body) as response:
        if response.status not in (200, 204):
            raise RuntimeError(f"Unexpected GitHub status: {response.status}")
    return f"GitHub accepted recovery for {slot.isoformat()}"


if __name__ == "__main__":
    print(run(dt.datetime.now(KST), os.environ["GASAN_ACTIONS_TOKEN"]))
