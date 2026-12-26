#!/usr/bin/env bash
set -euo pipefail
umask 077

recipient_file=.watch-recipient
state_file=.watch-state
telegram_api=${TELEGRAM_API:-https://api.telegram.org}

fail() {
  echo "$1" >&2
  exit 1
}

send() {
  local token
  token=$(sed -n 's/^TELEGRAM_TOKEN=//p' .env)
  printf 'url = "%s/bot%s/sendMessage"\n' "$telegram_api" "$token" \
    | curl --config - --silent --fail --max-time 20 --output /dev/null \
      --data-urlencode "chat_id=$(cat "$recipient_file")" \
      --data-urlencode "text=$1"
}

is_api_healthy() {
  [ "$(timeout 20 docker compose exec -T caddy wget -qO- http://api:8080/health 2> /dev/null)" = "Healthy" ]
}

is_worker_healthy() {
  local container
  container=$(docker compose ps --quiet worker 2> /dev/null) \
    && [ "$(docker inspect --format '{{.State.Health.Status}}' "$container" 2> /dev/null)" = "healthy" ]
}

find_problem() {
  is_worker_healthy || { echo "бот не працює"; return; }
  is_api_healthy || echo "застосунок «Гра» не відкривається"
}

check() {
  [ -s "$recipient_file" ] || fail "Run ./watch.sh schedule first."

  local problem state
  problem=$(find_problem)
  state=$(cat "$state_file" 2> /dev/null || echo ok)

  if [ -z "$problem" ]; then
    if [ "$state" = reported ]; then
      send "Zbir знову працює." || fail "The message is not sent."
    fi
    echo ok > "$state_file"
  elif [ "$state" = ok ]; then
    echo suspected > "$state_file"
  elif [ "$state" = suspected ]; then
    send "Zbir: $problem. Зайди на сервер і подивись docker compose ps та docker compose logs worker api." \
      || fail "The message is not sent."
    echo reported > "$state_file"
  fi
}

find_recipient() {
  docker compose exec -T postgres psql -U zbir -d zbir -v ON_ERROR_STOP=1 -qAtc \
    'SELECT DISTINCT "OrganizerTelegramId" FROM "Groups" g JOIN "JarConnections" j ON j."GroupId" = g."Id" WHERE "OrganizerTelegramId" IS NOT NULL' \
    | tr -d '\r'
}

schedule() {
  command -v crontab > /dev/null || fail "Install cron first."

  local recipient
  recipient=$(find_recipient)
  [[ "$recipient" =~ ^[0-9]+$ ]] || fail "Connect the jar and the group chat first."
  echo "$recipient" > "$recipient_file"
  send "Тут я напишу, якщо Zbir перестане працювати." \
    || fail "The message is not sent. Open a private chat with the bot and press Start."

  {
    crontab -l 2> /dev/null | grep -vF "./watch.sh check" || true
    echo "*/5 * * * * cd '$PWD' && ./watch.sh check > watch.log 2>&1"
  } | crontab -
  echo "Zbir will be checked every 5 minutes."
}

main() {
  cd "$(dirname "$0")"
  [ -f .env ] || fail "Copy .env.production.example to .env and fill it in."

  case "${1:-}" in
    check) check ;;
    schedule) schedule ;;
    *) fail "Usage: ./watch.sh check | schedule" ;;
  esac
  exit
}

main "$@"
