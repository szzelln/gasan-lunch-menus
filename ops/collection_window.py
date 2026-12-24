"""Allow delayed dinner jobs without admitting delayed morning runs."""
import datetime as dt
import os
import json
from zoneinfo import ZoneInfo


KST = ZoneInfo("Asia/Seoul")
SLOTS = (450, 510, *range(540, 781, 30), 990, 1050)
CRONS = {f"{slot % 60} {(slot // 60 - 9) % 24} * * *": slot for slot in SLOTS}


def scheduled_time(now, schedule):
    slot = CRONS.get(schedule)
    if slot is None:
        return None
    local = now.astimezone(KST)
    return local.replace(hour=slot // 60, minute=slot % 60, second=0, microsecond=0)


def allowed(now, schedule, event):
    if event == "workflow_dispatch":
        return True
    local = now.astimezone(KST)
    scheduled = scheduled_time(local, schedule)
    if scheduled is None:
        return False
    end = deadline(scheduled)
    return scheduled <= local < end


def deadline(scheduled):
    hour = 19 if scheduled.hour >= 16 else 13
    minute = 16 if (scheduled.hour, scheduled.minute) == (13, 0) else 1
    return scheduled.replace(hour=hour, minute=minute, second=0, microsecond=0)


def backup_slot(now):
    local = now.astimezone(KST)
    return local.hour * 60 + local.minute in SLOTS


def permit(now, schedule, event, backup):
    if not backup:
        return allowed(now, schedule, event)
    requested = dt.datetime.fromisoformat(backup)
    if requested.tzinfo is None:
        return False
    requested = requested.astimezone(KST)
    return (backup_slot(requested) and (requested.second, requested.microsecond) == (0, 0)
            and requested.date() == now.astimezone(KST).date()
            and dt.timedelta() <= now-requested < dt.timedelta(minutes=30)
            and now < deadline(requested))


if __name__ == "__main__":
    now = dt.datetime.now(KST)
    schedule = os.environ.get("SCHEDULE","")
    backup = os.environ.get("BACKUP","")
    try:
        opened = permit(now, schedule, os.environ["GITHUB_EVENT_NAME"], backup)
        planned = dt.datetime.fromisoformat(backup) if backup else scheduled_time(now, schedule)
    except ValueError:
        opened, planned = False, None
    created_at = None
    if schedule and os.getenv("ACTIONS_TOKEN"):
        from dispatch_menu import read_json, timestamp
        run_url = (f'{os.environ["GITHUB_API_URL"]}/repos/{os.environ["GITHUB_REPOSITORY"]}'
                   f'/actions/runs/{os.environ["GITHUB_RUN_ID"]}')
        created_at = timestamp(read_json(run_url, os.environ["ACTIONS_TOKEN"])["created_at"])
        opened = opened and created_at.astimezone(KST).date() == now.date()
    duplicate = False
    if opened and backup:
        from dispatch_menu import collection_status
        duplicate = collection_status(planned, now, os.environ["ACTIONS_TOKEN"],
                                      current_run=os.environ["GITHUB_RUN_ID"]) is not None
        opened = not duplicate
    result = dict(run_id=os.getenv("GITHUB_RUN_ID"), attempt=os.getenv("GITHUB_RUN_ATTEMPT"),
                  trigger="backup" if backup else "schedule" if schedule else "manual",
                  gate_at=now.isoformat(), created_at=created_at.isoformat() if created_at else None,
                  slot_today=planned.isoformat() if planned else None,
                  window="open" if opened else "skipped", duplicate=duplicate)
    print("Collection gate", json.dumps(result))
    source = schedule+" UTC" if schedule else ("backup "+backup if backup else "manual")
    with open(os.environ["GITHUB_STEP_SUMMARY"],"a") as summary:
        print(json.dumps(result), file=summary)
        print(f"Trigger `{source}` · started {now.isoformat(timespec='seconds')} · window {'open' if opened else 'skipped'}",file=summary)
    if opened:
        with open(os.environ["GITHUB_OUTPUT"],"a") as output:
            print("open=true",file=output)
        with open(os.environ["GITHUB_ENV"],"a") as env:
            print(f"COLLECTION_DAY={now.date()}",file=env)
            if schedule or backup:
                print(f"RETRY_BEFORE={deadline(planned.astimezone(KST)).isoformat()}", file=env)
