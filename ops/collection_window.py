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


if __name__ == "__main__":
    if allowed(dt.datetime.now(dt.timezone.utc), os.environ["SCHEDULE"], os.environ["GITHUB_EVENT_NAME"]):
        with open(os.environ["GITHUB_OUTPUT"], "a") as output:
            print("open=true", file=output)
