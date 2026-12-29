#!/usr/bin/env bash
set -euo pipefail

source_api=$1
source_worker=$2
repository=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
work=$(mktemp -d)
version=watch-test
stub=
export COMPOSE_PROJECT_NAME=zbir-watch-test
export COMPOSE_PATH_SEPARATOR=:
export TELEGRAM_API=http://127.0.0.1:18089

cleanup() {
  local result=$?
  [ -z "$stub" ] || kill "$stub" 2> /dev/null || true
  cd "$work"
  [ "$result" = 0 ] || docker compose logs --tail 30
  docker compose down --volumes > /dev/null 2>&1 || true
  docker image rm "ghcr.io/sayday16/zbir-api:$version" "ghcr.io/sayday16/zbir-worker:$version" > /dev/null 2>&1 || true
}

check() {
  [ "$2" = "$3" ] || { echo "$1: expected '$2', got '$3'" >&2; exit 1; }
  echo "ok: $1"
}

must_fail() {
  if "$@"; then
    echo "Must fail: $*" >&2
    exit 1
  fi
}

sql() {
  docker compose exec -T postgres psql -U zbir -d zbir -v ON_ERROR_STOP=1 -qAtc "$1" | tr -d '\r'
}

in_worker() {
  docker compose exec -T worker sh -c "$1"
}

wait_for_health() {
  local attempt
  for attempt in $(seq 60); do
    if [ "$(docker inspect --format '{{.State.Health.Status}}' "$(docker compose ps --quiet worker)")" = "$1" ]; then
      return
    fi
    sleep 1
  done
  echo "The worker is not $1" >&2
  exit 1
}

message_count() {
  wc -l < messages | tr -d ' '
}

git -C "$repository" archive HEAD | tar -x -C "$work"
cd "$work"
docker tag "$source_api" "ghcr.io/sayday16/zbir-api:$version"
docker tag "$source_worker" "ghcr.io/sayday16/zbir-worker:$version"
sed \
  -e "s|^COMPOSE_FILE=.*|&:tests/compose.loopback.yaml:compose.test.yaml|" \
  -e "s/^ZBIR_VERSION=.*/ZBIR_VERSION=$version/" \
  -e "s/^SITE_DOMAIN=.*/SITE_DOMAIN=localhost/" \
  -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$(openssl rand -hex 16)/" \
  -e "s/^RABBITMQ_PASSWORD=.*/RABBITMQ_PASSWORD=$(openssl rand -hex 16)/" \
  -e "s/^TELEGRAM_TOKEN=.*/TELEGRAM_TOKEN=1:test/" \
  -e "s/^MONOBANK_TOKEN=.*/MONOBANK_TOKEN=test/" \
  .env.production.example > .env
cat > compose.test.yaml <<'YAML'
services:
  worker:
    healthcheck:
      interval: 1s
      start_period: 1s
YAML
mkdir bin
cat > bin/crontab <<'SH'
#!/usr/bin/env bash
if [ "$1" = -l ]; then cat "$CRONTAB_FILE" 2> /dev/null; else lines=$(cat); echo "$lines" > "$CRONTAB_FILE"; fi
SH
chmod +x bin/crontab
export CRONTAB_FILE="$work/crontab.txt"
export PATH="$work/bin:$PATH"
echo "1 1 * * * other" > "$CRONTAB_FILE"
touch messages
trap cleanup EXIT
python=python3
"$python" --version > /dev/null 2>&1 || python=python
"$python" tests/telegram-stub.py 18089 messages &
stub=$!

docker compose up -d
wait_for_health unhealthy
check "a bot without Telegram is unhealthy, other jobs report" OutboxJob "$(in_worker 'ls /tmp/zbir-jobs' | grep Outbox)"
must_fail ./watch.sh schedule

docker compose run --rm --no-deps -T worker payments group-add Test > /dev/null
group=$(sql 'SELECT "Id" FROM "Groups"')
docker compose run --rm --no-deps -T worker payments member-add "$group" "Test Player" > /dev/null
sql "UPDATE \"Groups\" SET \"TelegramChatId\" = -5, \"OrganizerTelegramId\" = 42"
docker compose run --rm --no-deps -T worker payments jar-connect "$group" jar "$(sql 'SELECT "Id" FROM "Members"')" 2026-01-01
./watch.sh schedule
./watch.sh schedule
check "schedule keeps other cron lines" 1 "$(grep -c other "$CRONTAB_FILE")"
check "schedule adds one line" 1 "$(grep -c watch.sh "$CRONTAB_FILE")"
check "the organizer gets a test message" "/bot1:test/sendMessage|42" "$(tail -n 1 messages | cut -d'|' -f1,2)"

in_worker 'touch -d "+1 hour" /tmp/zbir-jobs/TelegramUpdatesJob'
wait_for_health healthy
: > messages
./watch.sh check
check "a working bot sends nothing" 0 "$(message_count)"

in_worker 'touch -d "-10 minutes" /tmp/zbir-jobs/TelegramUpdatesJob'
wait_for_health unhealthy
./watch.sh check
check "one bad check sends nothing" 0 "$(message_count)"
must_fail env TELEGRAM_API=http://127.0.0.1:1 ./watch.sh check
./watch.sh check
./watch.sh check
check "an outage is reported once, also after a failed attempt" 1 "$(message_count)"

in_worker 'touch -d "+1 hour" /tmp/zbir-jobs/TelegramUpdatesJob'
wait_for_health healthy
./watch.sh check
./watch.sh check
check "recovery is reported once" 2 "$(message_count)"

docker compose stop worker
./watch.sh check
./watch.sh check
check "a stopped worker is reported" 3 "$(message_count)"

docker compose start worker
in_worker 'touch -d "+1 hour" /tmp/zbir-jobs/TelegramUpdatesJob'
wait_for_health healthy
./watch.sh check
docker compose stop api
./watch.sh check
./watch.sh check
check "a stopped API is reported" 5 "$(message_count)"
