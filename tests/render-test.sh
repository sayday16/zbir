#!/usr/bin/env bash
set -euo pipefail

name=zbir-render-test
image=${1:-}
longest_start=${LONGEST_START_SECONDS:-90}
memory_limit_mb=512
memory_target_mb=400
address=http://127.0.0.1:18080
password=$(openssl rand -hex 16)
key=$(openssl rand -hex 16)

fail() {
  echo "$1" >&2
  exit 1
}

cleanup() {
  local result=$?
  [ "$result" = 0 ] || docker logs --tail 40 "$name-app" || true
  docker rm --force "$name-app" "$name-db" > /dev/null 2>&1 || true
  docker network rm "$name" > /dev/null 2>&1 || true
}

status() {
  curl --silent --output /dev/null --max-time 10 --write-out '%{http_code}' "$@" || true
}

check() {
  [ "$2" = "$3" ] || fail "$1: expected '$2', got '$3'"
  echo "ok: $1"
}

wait_until_started() {
  local started=$SECONDS path
  for path in live health; do
    until [ "$(status "$address/$path")" = 200 ]; do
      [ $((SECONDS - started)) -lt "$longest_start" ] || fail "The app did not start in $longest_start seconds."
      sleep 1
    done
    echo "ok: $1: /$path answers after $((SECONDS - started)) s"
  done
}

memory_mb() {
  docker exec "$name-app" cat /sys/fs/cgroup/memory.current | awk '{ print int($1 / 1048576) }'
}

trap cleanup EXIT

if [ -z "$image" ]; then
  image=$name
  docker build --quiet --tag "$image" .
fi

docker network create "$name" > /dev/null
docker run --detach --name "$name-db" --network "$name" \
  --env POSTGRES_USER=zbir --env POSTGRES_DB=zbir --env "POSTGRES_PASSWORD=$password" \
  postgres:17-alpine > /dev/null
timeout 60 bash -c "until docker exec $name-db pg_isready -q -h 127.0.0.1 -U zbir; do sleep 0.5; done"

docker run --detach --name "$name-app" --network "$name" \
  --memory "${memory_limit_mb}m" --memory-swap "${memory_limit_mb}m" --cpus 0.1 \
  --publish 127.0.0.1:18080:8080 \
  --env PORT=8080 --env DOTNET_gcServer=0 \
  --env Telegram__UseWebhook=true --env Telegram__Token=1:test --env Database__MigrateOnStartup=true \
  --env RENDER_EXTERNAL_URL=https://zbir.test --env "Wake__Key=$key" \
  --env "ConnectionStrings__Zbir=postgresql://zbir:$password@$name-db/zbir?sslmode=disable" \
  "$image" > /dev/null
wait_until_started "first start with migrations"

docker restart "$name-app" > /dev/null
wait_until_started "start after sleep"

check "Mini App page" 200 "$(status "$address/")"
check "wake without the key" 401 "$(status "$address/wake")"
check "wake with the key" 200 "$(status --header "X-Wake-Key: $key" "$address/wake")"
check "forged Telegram update" 401 "$(status --request POST --data '{}' "$address/telegram/updates")"

for _ in $(seq 40); do
  status "$address/api/groups" > /dev/null
done
used=$(memory_mb)
[ "$used" -lt "$memory_target_mb" ] || fail "The app uses $used MB."
echo "ok: memory is $used MB of $memory_limit_mb MB"
