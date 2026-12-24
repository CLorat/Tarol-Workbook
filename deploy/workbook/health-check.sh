#!/usr/bin/env bash
# Proves the image's two safeguards of W-34, on the image IMAGE and the compose file beside this script, which it takes down
# first and leaves down (the database's volume stays):
#
# 1. Without its connection string the image doesn't start, and says which setting is missing; with Workbook__InMemory=true
#    it starts in memory and /health/tarol says so (Degraded).
# 2. The image's HEALTHCHECK passes in Production, where nobody is signed in: Docker reports the container healthy. The same
#    probe on /api/me, which the image asked before, fails there.
#
#   WORKBOOK_DB_PASSWORD=… WORKBOOK_MASTER_KEY=… WORKBOOK_LINK_KEY=… health-check.sh [IMAGE] [PORT]
set -euo pipefail
image=${1:-tarol-workbook} port=${2:-8081}
cd "$(dirname "$0")"
work=$(mktemp -d)
name=workbook-health-check
cleanup() {
  if [[ $? -ne 0 ]]; then
    docker logs --tail 50 "$name" >&2 2>/dev/null || true
    docker compose logs --no-color --tail 100 workbook >&2 2>/dev/null || true
  fi
  docker rm -f "$name" >/dev/null 2>&1 || true
  docker compose down >/dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT
fail() { echo "health-check: $*" >&2; exit 1; }
status() { curl -s -o "$work/body" -w '%{http_code}' "$1" || true; }
wait_for() { for _ in $(seq 120); do [[ $(status "$1") == 200 ]] && return 0; sleep 1; done; fail "$1 never answered 200"; }

docker compose down >/dev/null 2>&1 || true

# 1. no connection string: the container ends, and its log names the setting
# (a host that starts keeps running: 20 s are enough to tell, the refusal comes within one)
code=0
timeout 20 docker run --name "$name" "$image" >"$work/refused.log" 2>&1 || code=$?
[[ $code -ne 0 && $code -ne 124 ]] || fail "the image started without ConnectionStrings__Workbook"
grep -q 'No connection string for the store (ConnectionStrings:Workbook' "$work/refused.log" \
  || { cat "$work/refused.log" >&2; fail "the image did not say that ConnectionStrings:Workbook is missing"; }
docker rm -f "$name" >/dev/null

docker run -d --name "$name" -p "127.0.0.1:$port:8080" -e Workbook__InMemory=true "$image" >/dev/null
wait_for "http://127.0.0.1:$port/health/ready"
[[ $(status "http://127.0.0.1:$port/health/tarol") == 200 ]] || fail "/health/tarol did not answer"
jq -e '.status == "Degraded" and .checks."tarol-store".status == "Degraded"' "$work/body" >/dev/null \
  || { cat "$work/body" >&2; fail "/health/tarol does not report the in-memory store"; }
docker rm -f "$name" >/dev/null

# 2. Production with PostgreSQL: nobody is signed in, and the container is healthy
WORKBOOK_ENVIRONMENT=Production WORKBOOK_IMAGE=$image WORKBOOK_PORT=$port docker compose up -d
wait_for "http://127.0.0.1:$port/health/ready"
[[ $(status "http://127.0.0.1:$port/health/live") == 200 ]] || fail "/health/live did not answer 200"
me=$(status "http://127.0.0.1:$port/api/me")
[[ $me != 200 ]] || fail "/api/me answered 200 in Production: this proves nothing about a host without a signed-in user"
container=$(docker compose ps -q workbook)
# the probe is the image's own: ["CMD", "/bin/bash", "-c", "<probe>"]
probe=$(docker inspect --format '{{json .Config.Healthcheck.Test}}' "$container" | jq -r '.[3]')
[[ $probe == *'/health/ready'* ]] || fail "the image's HEALTHCHECK does not ask /health/ready: $probe"
docker exec "$container" /bin/bash -c "$probe" || fail "the image's HEALTHCHECK fails in Production"
# on purpose: what the image asked before fails where nobody is signed in
if docker exec "$container" /bin/bash -c "${probe//\/health\/ready//api/me}"; then
  fail "the probe passes on /api/me too: it does not tell a signed-in answer from a ready host"
fi
# and Docker's own verdict (the first probe runs one interval after the start)
for _ in $(seq 90); do
  health=$(docker inspect --format '{{.State.Health.Status}}' "$container")
  [[ $health == starting ]] || break
  sleep 1
done
[[ $health == healthy ]] || fail "Docker reports the container as $health in Production"
echo "health-check: refused without its connection string; in memory when asked; healthy in Production (/api/me: $me)"
