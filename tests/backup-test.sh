#!/usr/bin/env bash
set -euo pipefail

source_api=$1
source_worker=$2
repository=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
work=$(mktemp -d)
version=backup-test
export COMPOSE_PROJECT_NAME=zbir-backup-test
export COMPOSE_PATH_SEPARATOR=:

cleanup() {
  local result=$?
  cd "$work"
  [ "$result" = 0 ] || docker compose logs --tail 30
  docker compose down --volumes > /dev/null 2>&1 || true
  docker image rm "ghcr.io/sayday16/zbir-api:$version" "ghcr.io/sayday16/zbir-worker:$version" > /dev/null 2>&1 || true
}

check() {
  [ "$2" = "$3" ] || { echo "$1: expected '$2', got '$3'" >&2; exit 1; }
  echo "ok: $1"
}

sql() {
  docker compose exec -T postgres psql -U zbir -d zbir -Atc "$1" | tr -d '\r'
}

count_groups() {
  sql 'SELECT count(*) FROM "Groups"'
}

add_group() {
  docker compose run --rm --no-deps -T worker payments group-add "$1" > /dev/null
}

find_copy() {
  find backups -name "zbir-$1-*.dump" | sort | tail -n 1
}

must_fail() {
  if "$@"; then
    echo "Must fail: $*" >&2
    exit 1
  fi
}

git -C "$repository" archive HEAD | tar -x -C "$work"
cd "$work"
docker tag "$source_api" "ghcr.io/sayday16/zbir-api:$version"
docker tag "$source_worker" "ghcr.io/sayday16/zbir-worker:$version"
sed \
  -e "s|^COMPOSE_FILE=.*|&:tests/compose.loopback.yaml|" \
  -e "s/^ZBIR_VERSION=.*/ZBIR_VERSION=$version/" \
  -e "s/^SITE_DOMAIN=.*/SITE_DOMAIN=localhost/" \
  -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$(openssl rand -hex 16)/" \
  -e "s/^RABBITMQ_PASSWORD=.*/RABBITMQ_PASSWORD=$(openssl rand -hex 16)/" \
  -e "s/^TELEGRAM_TOKEN=.*/TELEGRAM_TOKEN=1:test/" \
  -e "s/^MONOBANK_TOKEN=.*/MONOBANK_TOKEN=test/" \
  .env.production.example > .env
trap cleanup EXIT

docker compose up -d worker api
add_group First
./backup.sh create
copy=$(find_copy daily)
add_group Second

must_fail ./backup.sh restore "$copy" <<< no
echo broken > backups/broken.dump
must_fail ./backup.sh restore backups/broken.dump <<< yes
check "a cancelled or broken restore changes nothing" 2 "$(count_groups)"

./backup.sh restore "$copy" <<< yes
check "restore returns the saved data" 1 "$(count_groups)"
check "the worker runs after a restore" worker "$(docker compose ps --services --status running | grep -x worker)"
must_fail docker compose exec -T postgres psql -U zbir -d zbir -v ON_ERROR_STOP=1 -c 'TRUNCATE "LedgerEntries"'
echo "ok: the ledger is still protected"

./backup.sh restore "$(find_copy before-restore)" <<< yes
check "the replaced data can be returned" 2 "$(count_groups)"

sql "INSERT INTO \"__EFMigrationsHistory\" VALUES ('99990101000000_Future', '10.0.0')" > /dev/null
./backup.sh create newer
sql "DELETE FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\" = '99990101000000_Future'" > /dev/null
add_group Third
must_fail ./backup.sh restore "$(find_copy newer)" <<< yes
check "a backup of a newer version changes nothing" 3 "$(count_groups)"

for day in $(seq 10 29); do
  touch "backups/zbir-daily-202001$day-000000.dump"
done
./backup.sh create
check "only the last 14 copies are kept" 14 "$(find backups -name 'zbir-daily-*.dump' | wc -l | tr -d ' ')"
check "other copies are kept" 1 "$(find backups -name 'zbir-newer-*.dump' | wc -l | tr -d ' ')"
