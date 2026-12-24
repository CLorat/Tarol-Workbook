#!/usr/bin/env bash
# Proves photos are kept in PostgreSQL: "add" starts a run of a one-question checklist and uploads a photo; after a new
# container, "kept" finds the run by its reference, reads the photo back (the same bytes, so it was decrypted with the master
# key) and checks that the run's PDF holds an image. CI runs it around a restart.
#
#   photo-check.sh add|kept BASE_URL PHOTO.jpg
set -euo pipefail
mode=$1 base=$2 photo=$3
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
api() { curl -sf -H 'content-type: application/json' "$@"; }
# a list answers 503 until its projection has caught up: ask until it holds what is wanted (jq -e)
wait_for() {
  local url=$1 filter=$2
  for _ in $(seq 60); do
    curl -sf "$base$url" -o "$work/answer.json" && jq -e "$filter" "$work/answer.json" >/dev/null && return 0
    sleep 1
  done
  echo "photo-check: $url never answered $filter" >&2
  return 1
}
reference=PHOTO-CHECK-1

case "$mode" in
  add)
    checklist=$(api -X POST "$base/api/checklists" -d '{"title":"Photo check","customer":null,"description":null}' | jq -r .id)
    api -X POST "$base/api/checklists/$checklist/save-draft" -d '{"draft":"Photo of the load: photo"}' >/dev/null
    api -X POST "$base/api/checklists/$checklist/publish-checklist" -d '{}' >/dev/null
    # a run copies the value lists' values when it starts: the seed created the lists (W-27)
    wait_for "/api/value-lists-index?limit=1" '.items | length == 1'
    lists=$(jq -r '.items[0].id' "$work/answer.json")
    run=$(api -X POST "$base/api/runs" -d "{\"checklist\":\"$checklist\",\"reference\":\"$reference\",\"performedBy\":\"CI\",\"lists\":\"$lists\"}" | jq -r .id)
    curl -sf -X POST "$base/api/run-photos" -F "input={\"run\":\"$run\",\"item\":\"photo-of-the-load\"};type=application/json" \
      -F "photo=@$photo;type=image/jpeg" >/dev/null
    # a reaction notes the photo on the run
    wait_for "/api/runs/$run" '.photos | length == 1'
    ;;
  kept)
    wait_for "/api/runs?limit=50" "any(.items[]; .reference == \"$reference\")"
    run=$(jq -r ".items[] | select(.reference == \"$reference\") | .id" "$work/answer.json")
    wait_for "/api/runs/$run" '.photos | length == 1'
    id=$(jq -r '.photos[0].photo' "$work/answer.json")
    curl -sf "$base/api/run-photos/$id/photo" -o "$work/photo"
    cmp -s "$work/photo" "$photo" || { echo "photo-check: the photo read back differs from the one sent" >&2; exit 1; }
    curl -sf "$base/api/runs/$run/pdf" -o "$work/run.pdf"
    grep -aq '/Subtype /Image' "$work/run.pdf" || { echo "photo-check: the PDF holds no image" >&2; exit 1; }
    echo "photo-check: the photo outlived the container and is in the PDF"
    ;;
  *) echo "usage: photo-check.sh add|kept BASE_URL PHOTO.jpg" >&2; exit 2 ;;
esac
