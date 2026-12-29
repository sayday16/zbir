#!/usr/bin/env bash
set -euo pipefail

source_api=$1
source_worker=$2
repository=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
work=$(mktemp -d)
export COMPOSE_PROJECT_NAME=zbir-deploy-test
export COMPOSE_PATH_SEPARATOR=:

cleanup() {
  local result=$?
  if [ -f "$work/server/.env" ]; then
    cd "$work/server"
    [ "$result" = 0 ] || docker compose logs --tail 30
    docker compose down --volumes > /dev/null 2>&1 || true
  fi
  for version in "${versions[@]}"; do
    docker image rm "ghcr.io/sayday16/zbir-api:$version" "ghcr.io/sayday16/zbir-worker:$version" > /dev/null 2>&1 || true
  done
  cd /
  rm -rf "$work"
}

versions=()
trap cleanup EXIT

check() {
  [ "$2" = "$3" ] || { echo "$1: expected '$2', got '$3'" >&2; exit 1; }
  echo "ok: $1"
}

running_version() {
  docker compose ps "$1" --format '{{.Image}}' | sed 's/.*://'
}

release() {
  local version
  git -C "$work/author" add --all
  git -C "$work/author" -c user.name=test -c user.email=test@example.com commit --quiet --allow-empty --message "$1"
  git -C "$work/author" push --quiet origin HEAD:main
  version=$(git -C "$work/author" rev-parse HEAD)
  versions+=("$version")
  if [ "${2:-}" != "without images" ]; then
    docker tag "$source_api" "ghcr.io/sayday16/zbir-api:$version"
    docker tag "$source_worker" "ghcr.io/sayday16/zbir-worker:$version"
  fi
}

git init --quiet --bare --initial-branch main "$work/origin"
git init --quiet "$work/author"
git -C "$repository" archive HEAD | tar -x -C "$work/author"
git -C "$work/author" remote add origin "$work/origin"
release first
git clone --quiet "$work/origin" "$work/server"
cd "$work/server"

sed \
  -e "s|^COMPOSE_FILE=.*|&:tests/compose.loopback.yaml|" \
  -e "s/^SITE_DOMAIN=.*/SITE_DOMAIN=localhost/" \
  -e "s/^POSTGRES_PASSWORD=.*/POSTGRES_PASSWORD=$(openssl rand -hex 16)/" \
  -e "s/^RABBITMQ_PASSWORD=.*/RABBITMQ_PASSWORD=$(openssl rand -hex 16)/" \
  -e "s/^TELEGRAM_TOKEN=.*/TELEGRAM_TOKEN=1:test/" \
  -e "s/^MONOBANK_TOKEN=.*/MONOBANK_TOKEN=test/" \
  .env.production.example > .env

./deploy.sh update
check "the first version runs" "${versions[0]}" "$(running_version api)"
if ./deploy.sh rollback; then exit 1; fi
docker compose run --rm worker payments group-add Kept > /dev/null

release second
./deploy.sh update
check "update starts the new API" "${versions[1]}" "$(running_version api)"
check "update starts the new worker" "${versions[1]}" "$(running_version worker)"

check "update saves a backup" 1 "$(find backups -name 'zbir-before-update-*.dump' | wc -l | tr -d ' ')"

./deploy.sh rollback
check "rollback starts the previous version" "${versions[0]}" "$(running_version api)"
check "data is kept" 1 "$(docker compose exec -T postgres psql -U zbir -d zbir -Atc 'SELECT count(*) FROM "Groups"')"

release "third without images" "without images"
if ./deploy.sh update; then exit 1; fi
check "a missing image changes nothing" "${versions[0]}" "$(running_version api)"
check "a missing image keeps the files" "${versions[0]}" "$(git rev-parse HEAD)"

echo > "$work/author/src/Zbir.Infrastructure/Persistence/Migrations/Test.cs"
release "fourth with a migration"
./deploy.sh update
if ./deploy.sh rollback; then exit 1; fi
check "rollback stops when the database changed" "${versions[3]}" "$(running_version api)"
