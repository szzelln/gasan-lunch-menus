#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
project=${1:?Provide the dedicated Firebase project ID}
region=asia-northeast3
job=gasan-menu
publisher="menu-publisher@$project.iam.gserviceaccount.com"
scheduler="menu-scheduler@$project.iam.gserviceaccount.com"

cloud() {
    gcloud --project="$project" "$@"
}

cloud services enable run.googleapis.com cloudscheduler.googleapis.com \
    cloudbuild.googleapis.com artifactregistry.googleapis.com \
    firebasehosting.googleapis.com iam.googleapis.com

for name in menu-publisher menu-scheduler; do
    if ! cloud iam service-accounts describe "$name@$project.iam.gserviceaccount.com" >/dev/null; then
        cloud iam service-accounts create "$name"
    fi
done
cloud projects add-iam-policy-binding "$project" --member="serviceAccount:$publisher" \
    --role=roles/firebasehosting.admin --condition=None >/dev/null
cloud run jobs deploy "$job" --source=. --region="$region" \
    --service-account="$publisher" --set-env-vars="FIREBASE_PROJECT_ID=$project" \
    --cpu=1 --memory=1Gi --tasks=1 --max-retries=1 --task-timeout=240s --quiet
cloud run jobs add-iam-policy-binding "$job" --region="$region" \
    --member="serviceAccount:$scheduler" --role=roles/run.invoker >/dev/null

# Validate the first publication before enabling periodic runs.
cloud run jobs execute "$job" --region="$region" --wait
curl -fsS "https://$project.web.app/today.json" | python3 -c '
import datetime, json, sys
today = datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=9))).date()
feed = json.load(sys.stdin)
if feed["date"] != str(today) or not any(feed["list"]):
    raise SystemExit("No current menu available")
print("Verified", feed["date"], feed["checked"])
'

schedule_menu() {
    local action=create
    if cloud scheduler jobs describe "$1" --location="$region" >/dev/null; then
        action=update
    fi
    cloud scheduler jobs "$action" http "$1" --location="$region" \
        --schedule="$2" --time-zone=Asia/Seoul --http-method=POST \
        --uri="https://run.googleapis.com/v2/projects/$project/locations/$region/jobs/$job:run" \
        --oauth-service-account-email="$scheduler"
}
schedule_menu gasan-morning '*/10 8-12 * * *'
schedule_menu gasan-noon-close '0 13 * * *'
