"""Allow delayed dinner jobs without admitting delayed morning runs."""
import datetime as dt
import os
from zoneinfo import ZoneInfo


def allowed(now, schedule, event):
    if event == "workflow_dispatch":
        return True
    clock = now.astimezone(ZoneInfo("Asia/Seoul")).strftime("%H%M")
    if schedule == "30 7,8 * * *":
        return "1630" <= clock <= "1900"
    if schedule == "30 22,23 * * *":
        return "0730" <= clock <= "1300"
    return "0900" <= clock <= "1300"


KST = ZoneInfo("Asia/Seoul")
SLOTS = (450,510,*range(540,781,30),990,1050)


def backup_slot(now):
    local = now.astimezone(KST)
    return local.hour*60+local.minute in SLOTS


def permit(now, schedule, event, backup):
    if not backup:
        return allowed(now,schedule,event)
    requested = dt.datetime.fromisoformat(backup)
    return (requested.tzinfo is not None and backup_slot(requested)
            and dt.timedelta() <= now-requested < dt.timedelta(minutes=30)
            and allowed(now,"30 7,8 * * *" if requested.astimezone(KST).hour >= 16
                        else "30 22,23 * * *","schedule"))


if __name__ == "__main__":
    now = dt.datetime.now(KST)
    schedule = os.environ.get("SCHEDULE","")
    backup = os.environ.get("BACKUP","")
    opened = permit(now,schedule,os.environ["GITHUB_EVENT_NAME"],backup)
    source = schedule+" UTC" if schedule else ("backup "+backup if backup else "manual")
    with open(os.environ["GITHUB_STEP_SUMMARY"],"a") as summary:
        print(f"Trigger `{source}` · started {now.isoformat(timespec='seconds')} · window {'open' if opened else 'skipped'}",file=summary)
    if opened:
        with open(os.environ["GITHUB_OUTPUT"],"a") as output:
            print("open=true",file=output)
        with open(os.environ["GITHUB_ENV"],"a") as env:
            print(f"COLLECTION_DAY={now.date()}",file=env)
            if schedule or backup:
                end = "19:01" if now.hour>=16 else "13:01"
                print(f"RETRY_BEFORE={now.date()}T{end}:00+09:00",file=env)
