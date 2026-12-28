#!/usr/bin/env bash
# Builds the container and checks it, with its own name, port and data. Needs Docker, curl and jq.
set -euo pipefail
cd "$(dirname "$0")/.."

export HANDSHAKES_NAME=handshakes-test HANDSHAKES_PORT=5082 HANDSHAKES_TIME_ZONE=Asia/Tokyo
address=http://localhost:$HANDSHAKES_PORT
volume=$HANDSHAKES_NAME-data
expected=$(mktemp)

fail() { echo "FAILED: $1" >&2; exit 1; }
status() { curl --silent --output /dev/null --write-out '%{http_code}' "$@"; }
send() { curl --silent --show-error --fail-with-body "$@"; }
people() { send "$address/api/people" | jq --raw-output '.people[].name'; }
start() {
  docker compose up --detach --no-build
  for _ in $(seq 60); do
    [ "$(status "$address/api/backups")" = 200 ] && return
    sleep 1
  done
  fail "the app does not answer"
}

# Never touch data that this test did not make.
if docker volume inspect "$volume" >/dev/null 2>&1; then
  fail "the volume $volume already exists. Remove it if it is left from an earlier test."
fi
clean_up() {
  result=$?
  [ $result = 0 ] || docker compose logs --tail 40
  rm "$expected"
  docker compose down || true
  docker volume rm "$volume" >/dev/null || true
}
trap clean_up EXIT

# With --no-build, it checks an image that was built before.
[ "${1:-}" = --no-build ] || docker compose build --pull
docker volume create "$volume" >/dev/null
start
container=$(docker compose ps --quiet)

echo "== The page and its data"
send "$address/" | grep --quiet '<div id="root">' || fail "the page is missing"
script=$(send "$address/" | grep --only-matching '/assets/[^"]*\.js' | head -1)
[ "$(status "$address$script")" = 200 ] || fail "the script of the page is missing"
[ -z "$(people)" ] || fail "a new container must be empty"

echo "== Who can use it"
[ "$(docker inspect --format '{{json .HostConfig.PortBindings}}' "$container")" = \
  '{"8080/tcp":[{"HostIp":"127.0.0.1","HostPort":"5082"}]}' ] || fail "other computers can reach the app"
[ "$(status --header 'Host: example.com' "$address/api/people")" = 400 ] || fail "another host name is accepted"
[ "$(status --request POST --header 'Origin: http://example.com' "$address/api/backups")" = 403 ] || fail "another website can change data"
user=$(docker inspect --format '{{.Config.User}}' "$container")
[[ "$user" =~ ^[1-9][0-9]*$ ]] || fail "it runs as administrator"
[ "$(docker inspect --format '{{.HostConfig.ReadonlyRootfs}} {{.HostConfig.CapDrop}} {{.HostConfig.SecurityOpt}}' "$container")" = \
  'true [ALL] [no-new-privileges:true]' ] || fail "it has more rights than it needs"

echo "== Backup, restore and a new container"
person=$(send --json '{"name":"Łucja Testowa","description":null}' "$address/api/people" | jq --raw-output .id)
backup=$(send --request POST "$address/api/backups" | jq --raw-output .fileName)
[[ "$backup" == *-$(TZ=$HANDSHAKES_TIME_ZONE date +%Y%m%d)-* ]] || fail "the time zone is not used"
send --request DELETE "$address/api/people/$person"
[ -z "$(people)" ] || fail "the person was not deleted"
send --request POST "$address/api/backups/$backup/restore"
[ "$(people)" = "Łucja Testowa" ] || fail "the backup did not bring the person back"
[ "$(send --get --data-urlencode 'name=lucja' "$address/api/people" | jq '.people | length')" = 1 ] || fail "searching without Polish letters fails"

# A backup from elsewhere, made by the app itself with made-up people.
added=$(send --header 'Content-Type: application/zip' --data-binary @tests/Handshakes.Api.Tests/backup-with-evidence.zip \
  "$address/api/backups/upload" | jq --raw-output .fileName)
send --request POST "$address/api/backups/$added/restore"
people >"$expected"
[ -s "$expected" ] && ! grep --quiet Testowa "$expected" || fail "the backup from elsewhere was not restored"

docker compose down --volumes
start
[ "$(docker compose ps --quiet)" != "$container" ] || fail "this is still the old container"
people | cmp - "$expected" || fail "the new container lost the data"
[ "$(send "$address/api/backups" | jq '.backups | length')" = 4 ] || fail "the new container lost the backups"

echo "All container checks passed."
