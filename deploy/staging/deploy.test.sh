#!/usr/bin/env bash
# Runs deploy.sh against a fake docker and checks it: only with --reset is the database volume removed, only after a dump,
# never when the dump fails or the database isn't running; .db-password is kept; a count of the events that fails is never
# read as 0; a store that lost events fails the deploy. And the workflows: a push deploy passes the tag only, only a deploy
# started by hand resets. CI runs it (repository job). Taken over from Tarol Atlas.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/bin"
cat > "$work/bin/docker" <<'FAKE'
#!/usr/bin/env bash
echo "docker $*" >> "$LOG"
case "$*" in
  "compose ps -q --status running postgres") [[ "$PG_UP" == true ]] && echo pg ;;
  *pg_dump*) [[ "$DUMP_FAILS" == true ]] && exit 1; echo dump ;;
  *to_regclass*) [[ "${PSQL_TABLE:-t}" == t ]] && echo t || echo f ;;
  *psql*) # PSQL_FAILS: how many counts fail first (-1: all); AFTER: the count from the second on
    n=$(cat "$LOG.psql" 2>/dev/null || echo 0); echo $((n + 1)) > "$LOG.psql"
    if [[ "${PSQL_FAILS:-0}" == -1 || $n -lt ${PSQL_FAILS:-0} ]]; then
      echo 'psql: error: FATAL:  sorry, too many clients already' >&2; exit 2
    fi
    if [[ $n -ge 1 && -n "${AFTER:-}" ]]; then echo "$AFTER"; else echo 107; fi ;;
  "compose ps -q workbook") echo workbook ;;
  inspect*) echo healthy ;;
  "volume inspect"*) exit 1 ;;
  "network inspect"*) [[ "${EDGE:-}" == up ]] || exit 1 ;;
esac
exit 0
FAKE
chmod +x "$work/bin/docker"

failures=0
run() { # name, expected exit, PG_UP, DUMP_FAILS, args…
  local name=$1 expected=$2 dir="$work/$1"
  mkdir -p "$dir"
  cp "$here/deploy.sh" "$dir/"
  printf 'WORKBOOK_IMAGE_TAG=sha-x\n' > "$dir/.env"
  printf 'secret\n' > "$dir/.db-password"
  : > "$dir/log"
  set +e
  printf 'user\ntoken\n' | PATH="$work/bin:$PATH" LOG="$dir/log" PG_UP=$3 DUMP_FAILS=$4 EVENTS_RETRY_SECONDS=0 \
    "$dir/deploy.sh" "${@:5}" > "$dir/out" 2>&1
  local status=$?
  set -e
  [[ $status == "$expected" ]] || { echo "FAIL $name: exit $status, expected $expected"; cat "$dir/out"; failures=$((failures + 1)); }
  [[ "$(cat "$dir/.db-password")" == secret ]] || { echo "FAIL $name: .db-password changed"; failures=$((failures + 1)); }
}
removed() { grep -q 'volume rm workbook-staging_workbook-db' "$work/$1/log"; }
expect() { # name, description, command…
  local name=$1 what=$2; shift 2
  "$@" || { echo "FAIL $name: $what"; cat "$work/$name/out" 2>/dev/null || true; failures=$((failures + 1)); }
}

run plain 0 true false
expect plain "keeps the volume" bash -c "! grep -q 'volume rm' '$work/plain/log'"
expect plain "counts the events" grep -q '107 before, 107 after' "$work/plain/out"
expect plain "adds the database password to .env" grep -qx 'WORKBOOK_DB_PASSWORD=secret' "$work/plain/.env"
expect plain "creates the shared network when it is missing" grep -q 'network create edge' "$work/plain/log"
EDGE=up run edge-there 0 true false
expect edge-there "keeps the network Atlas made" bash -c "! grep -q 'network create' '$work/edge-there/log'"
expect workflow "Workbook joins edge as workbook, which Atlas's Caddyfile routes to" \
  bash -c "grep -A3 'edge:' '$here/compose.yml' | grep -q 'aliases: \\[workbook\\]'"
expect workflow "Workbook publishes no port (Atlas's Caddy holds 80 and 443)" bash -c "! grep -q 'ports:' '$here/compose.yml'"
expect plain "dumps before it pulls" bash -c "d=\$(grep -n pg_dump '$work/plain/log' | head -1 | cut -d: -f1); \
  p=\$(grep -n 'compose pull' '$work/plain/log' | head -1 | cut -d: -f1); [[ -n \$d && -n \$p && \$d -lt \$p ]]"

run reset 0 true false --reset
expect reset "removes the volume" removed reset
expect reset "dumps before it removes" bash -c "d=\$(grep -n pg_dump '$work/reset/log' | head -1 | cut -d: -f1); \
  r=\$(grep -n 'volume rm' '$work/reset/log' | head -1 | cut -d: -f1); [[ -n \$d && -n \$r && \$d -lt \$r ]]"
expect reset "starts from an empty store" grep -q '0 before, 107 after' "$work/reset/out"

run dump-fails 1 true true --reset
expect dump-fails "keeps the volume" bash -c "! removed dump-fails 2>/dev/null; ! grep -q 'volume rm' '$work/dump-fails/log'"

run no-database 1 false false --reset
expect no-database "keeps the volume" bash -c "! grep -q 'volume rm' '$work/no-database/log'"
expect no-database "says why" grep -q 'reset refused' "$work/no-database/out"

run unknown-argument 2 true false --wipe
expect unknown-argument "keeps the volume" bash -c "! grep -q 'volume rm' '$work/unknown-argument/log'"

PSQL_FAILS=2 run count-retried 0 true false
expect count-retried "shows psql's error" grep -q 'counting failed (try 1 of 5): psql: error: FATAL:  sorry, too many clients' "$work/count-retried/out"
expect count-retried "counts once psql answers" grep -q '107 before, 107 after' "$work/count-retried/out"
PSQL_FAILS=-1 run count-fails 1 true false
expect count-fails "says the count failed" grep -q 'the events could not be counted before the upgrade' "$work/count-fails/out"
expect count-fails "changes nothing" bash -c "! grep -q 'compose up' '$work/count-fails/log'"

AFTER=100 run lost 1 true false
expect lost "says the store lost events" grep -q 'the store lost events: 107 before, 100 after' "$work/lost/out"

PSQL_TABLE=f run no-table-yet 0 true false
expect no-table-yet "counts 0 before Workbook made its table" grep -q 'events in the store: 0 before' "$work/no-table-yet/out"

# a push deploy is called from ci.yml with the tag only, and deploy.yml resets only on workflow_dispatch
expect workflow "ci.yml passes the tag only" bash -c "sed -n '/uses: .\/.github\/workflows\/deploy.yml/,/secrets:/p' \
  '$here/../../.github/workflows/ci.yml' | grep -E '^ +[a-z_]+:' | grep -vE '^ +(uses|with|tag|secrets):' | grep -q . && exit 1 || exit 0"
expect workflow "deploy.yml resets only by hand" \
  grep -qF "RESET: \${{ github.event_name == 'workflow_dispatch' && inputs.reset == true }}" "$here/../../.github/workflows/deploy.yml"
# the pool leaves PostgreSQL connections for the deploy's psql and pg_dump
for file in "$here/compose.yml" "$here/../workbook/compose.yml"; do
  pool=$(grep -oE 'Maximum Pool Size=[0-9]+' "$file" | grep -oE '[0-9]+$' || echo 100)
  max=$(grep -oE 'max_connections=[0-9]+' "$file" | grep -oE '[0-9]+$' || echo 100)
  expect workflow "$(basename "$(dirname "$file")")'s pool ($pool) leaves 50 of PostgreSQL's $max connections free" \
    test $((max - pool)) -ge 50
done

(( failures == 0 )) && echo "deploy.sh: all checks passed"
exit $(( failures > 0 ))
