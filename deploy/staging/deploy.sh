#!/usr/bin/env bash
# Runs on the VM in /opt/workbook, called by .github/workflows/deploy.yml over SSH after it copied compose.yml, Caddyfile and
# this script and wrote .env (WORKBOOK_IMAGE_TAG and the rest). Reads the GitHub user and the job's GITHUB_TOKEN (packages:
# read, valid only while the job runs) from stdin, one per line, and logs docker in to GHCR only for the pull.
#
#   printf '%s\n%s\n' "$GITHUB_ACTOR" "$GITHUB_TOKEN" | deploy.sh [--reset]
#
# --reset (only from a deploy started by hand with reset=true, never on a push): after the usual dump, the stack goes down
# and the database volume is removed, so Workbook starts on an empty store and loads the seed. .db-password is kept, so the
# new database gets the same password. Refused when the database isn't running or the dump fails: no reset without a backup.
#
# Before an upgrade it dumps the database to backups/ (the last 10 are kept); afterwards it waits until Workbook is healthy
# and checks that the store holds at least the events it held before (the filled-in checklists are records: none may go).
# Taken over from Tarol Atlas's deploy.sh, without GLPI.
set -euo pipefail
cd "$(dirname "$0")"
reset=false
case "${1:-}" in
  '') ;;
  --reset) reset=true ;;
  *) echo "usage: deploy.sh [--reset]" >&2; exit 2 ;;
esac
umask 077
IFS= read -r user
IFS= read -r token
trap 'docker logout ghcr.io >/dev/null 2>&1 || true' EXIT
printf '%s' "$token" | docker login ghcr.io --username "$user" --password-stdin >/dev/null
unset token

# The database password: generated on the first deploy, kept in .db-password (0600) and added to .env for compose. Lost with
# a database that exists, it can't be made up again: stop rather than start Workbook with a password the database refuses.
if [[ ! -s .db-password ]]; then
  if docker volume inspect workbook-staging_workbook-db >/dev/null 2>&1; then
    echo "the database volume exists but /opt/workbook/.db-password is missing; restore it (deploy/README.md)" >&2
    exit 1
  fi
  od -An -N24 -tx1 /dev/urandom | tr -d ' \n' > .db-password
fi
sed -i '/^WORKBOOK_DB_PASSWORD=/d' .env
printf 'WORKBOOK_DB_PASSWORD=%s\n' "$(cat .db-password)" >> .env

# The number of events in the store, 0 before Workbook first created its table. A count psql can't give is never 0: psql's
# error goes to stderr, the count is tried a few times, then it fails (Atlas once read "1028 before, 0 after" from a failed
# psql).
events() {
  local try out
  for try in 1 2 3 4 5; do
    if out=$(docker compose exec -T postgres psql -U workbook -d workbook -tA -v ON_ERROR_STOP=1 \
        -c "SELECT to_regclass('tarol.events') IS NOT NULL" 2>&1) && [[ "$out" == f ]]; then
      echo 0
      return 0
    fi
    if [[ "$out" == t ]] && out=$(docker compose exec -T postgres psql -U workbook -d workbook -tA -v ON_ERROR_STOP=1 \
        -c 'SELECT count(*) FROM tarol.events' 2>&1) && [[ "$out" =~ ^[0-9]+$ ]]; then
      echo "$out"
      return 0
    fi
    echo "events: counting failed (try $try of 5): ${out:-no answer}" >&2
    sleep "${EVENTS_RETRY_SECONDS:-3}"
  done
  return 1
}
before=0
if [[ -n "$(docker compose ps -q --status running postgres 2>/dev/null)" ]]; then
  mkdir -p backups
  dump="backups/workbook-$(date -u +%Y%m%dT%H%M%SZ).dump"
  docker compose exec -T postgres pg_dump -U workbook -d workbook -Fc > "$dump"
  echo "backup: $dump ($(du -h "$dump" | cut -f1))"
  ls -1t backups/*.dump | tail -n +11 | xargs -r rm --
  before=$(events) || { echo "the events could not be counted before the upgrade; nothing was changed" >&2; exit 1; }
fi

if [[ "$reset" == true ]]; then
  [[ -n "${dump:-}" && -s "$dump" ]] || { echo "reset refused: no backup was taken (is the database running?)" >&2; exit 1; }
  echo "reset: $before events kept in $dump; removing the database volume"
  docker compose down
  docker volume rm workbook-staging_workbook-db >/dev/null
  before=0
fi

docker compose pull --quiet
docker compose up -d --remove-orphans
# Caddy reads its Caddyfile only when it starts, and compose doesn't see a changed bind-mounted file: recreate it when the
# Caddyfile changed since the last deploy. Its certificates stay in the volume caddy-data.
caddyfile=$(sha256sum Caddyfile)
if [[ "$caddyfile" != "$(cat .caddyfile.sha256 2>/dev/null || true)" ]]; then
  docker compose up -d --force-recreate --no-deps caddy
  printf '%s\n' "$caddyfile" > .caddyfile.sha256
fi

container=$(docker compose ps -q workbook)
status=starting
for _ in $(seq 90); do
  status=$(docker inspect --format '{{.State.Health.Status}}' "$container")
  [[ "$status" == healthy ]] && break
  sleep 2
done
docker compose ps --format 'table {{.Service}}\t{{.Image}}\t{{.Status}}'
[[ "$status" == healthy ]] || { echo "workbook is $status after three minutes" >&2; docker compose logs --tail 80 workbook >&2; exit 1; }
after=$(events) || { echo "the events could not be counted after the start ($before before): a failed count, not a loss" >&2; exit 1; }
echo "events in the store: $before before, $after after"
(( after >= before )) || { echo "the store lost events: $before before, $after after" >&2; exit 1; }

# Unused images built more than a week ago go (until = creation time); a rollback to an older tag pulls it again.
docker image prune --all --force --filter "until=168h" >/dev/null
