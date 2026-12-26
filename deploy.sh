#!/usr/bin/env bash
set -euo pipefail

images=(ghcr.io/sayday16/zbir-api ghcr.io/sayday16/zbir-worker)
previous_file=.previous-version
migrations=src/Zbir.Infrastructure/Persistence/Migrations

fail() {
  echo "$1" >&2
  exit 1
}

current_version() {
  sed -n 's/^ZBIR_VERSION=//p' .env
}

pull_images() {
  local image
  for image in "${images[@]}"; do
    docker image inspect "$image:$1" > /dev/null 2>&1 \
      || docker pull --quiet "$image:$1" \
      || fail "Image $image:$1 is not available. Check that CI for this version is finished. Nothing was changed."
  done
}

is_healthy() {
  [ "$(docker compose exec -T caddy wget -qO- http://api:8080/health 2> /dev/null)" = "Healthy" ] \
    && docker compose ps --services --status running | grep -qx worker
}

wait_until_healthy() {
  local attempt
  for attempt in $(seq 30); do
    if is_healthy; then
      return
    fi
    sleep 2
  done
  fail "Version $1 is started but not healthy. See 'docker compose logs', or run './deploy.sh rollback'."
}

remove_old_images() {
  local image tag
  for image in "${images[@]}"; do
    for tag in $(docker image ls "$image" --format '{{.Tag}}'); do
      if [ "$tag" != "$1" ] && [ "$tag" != "$2" ]; then
        docker image rm "$image:$tag" > /dev/null || true
      fi
    done
  done
}

deploy() {
  local target=$1 current
  current=$(current_version)

  pull_images "$target"

  if docker compose ps --services --status running 2> /dev/null | grep -qx postgres; then
    ./backup.sh create before-update
  fi

  git checkout --quiet --detach "$target"

  if [ -n "$current" ] && [ "$current" != "$target" ]; then
    echo "$current" > "$previous_file"
  fi

  sed -i "s/^ZBIR_VERSION=.*/ZBIR_VERSION=$target/" .env
  docker compose up -d --remove-orphans
  wait_until_healthy "$target"
  remove_old_images "$target" "$(cat "$previous_file" 2> /dev/null || true)"
  echo "Version $target is running."
}

update() {
  git fetch --quiet origin main
  deploy "$(git rev-parse FETCH_HEAD)"
}

rollback() {
  [ -s "$previous_file" ] || fail "There is no previous version."

  local previous current
  previous=$(cat "$previous_file")
  current=$(current_version)
  git diff --quiet "$previous" "$current" -- "$migrations" \
    || fail "The database changed between these versions, so the old one may not work with it. Nothing was changed."
  deploy "$previous"
}

main() {
  cd "$(dirname "$0")"
  [ -f .env ] || fail "Copy .env.production.example to .env and fill it in."
  grep -q '^ZBIR_VERSION=' .env || fail "Add the line ZBIR_VERSION= to .env."

  case "${1:-}" in
    update) update ;;
    rollback) rollback ;;
    *) fail "Usage: ./deploy.sh update | rollback" ;;
  esac
  exit
}

main "$@"
