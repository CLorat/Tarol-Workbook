#!/usr/bin/env bash
# The test site's health check through the proxy, run by the deploy job after deploy.sh: Workbook answers /api/me with 200
# with the password and 401 without, and serves the app. AUTH_USER and AUTH_PASSWORD come from the environment. Retries while
# Caddy starts or gets its certificate.
#
#   AUTH_USER=… AUTH_PASSWORD=… deploy/staging/check.sh check.lorat.eu [https]
set -euo pipefail
domain=$1
scheme=${2:-https}
netrc="$(mktemp)"
trap 'rm -f "$netrc"' EXIT
printf 'machine %s login %s password %s\n' "$domain" "$AUTH_USER" "$AUTH_PASSWORD" > "$netrc"
url="$scheme://$domain/api/me"
# curl prints 000 and fails while Caddy starts or gets its certificate: keep retrying
check() { curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$@" || true; }
code=000
for i in $(seq 24); do
  code=$(check --netrc-file "$netrc" "$url")
  echo "attempt $i: workbook $code"
  [[ "$code" == 200 ]] && break
  sleep 5
done
[[ "$code" == 200 ]] || { echo "::error::the test site did not answer after the deploy"; exit 1; }
code=$(check "$url")
[[ "$code" == 401 ]] || { echo "::error::$url answered $code without a password"; exit 1; }
page=$(curl -s --max-time 10 --netrc-file "$netrc" "$scheme://$domain/" || true)
grep -q '<div id="app">' <<< "$page" || { echo "::error::$scheme://$domain/ does not serve the app"; exit 1; }
echo "the test site answers: Workbook at https://$domain"
if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
  echo "Deployed: Workbook at https://$domain" >> "$GITHUB_STEP_SUMMARY"
fi
