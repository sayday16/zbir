#!/usr/bin/env bash
set -euo pipefail
umask 077

kept_copies=14
restored_database=zbir_restore
migrations=src/Zbir.Infrastructure/Persistence/Migrations

fail() {
  echo "$1" >&2
  exit 1
}

postgres() {
  docker compose exec -T postgres "$@"
}

sql() {
  postgres psql -U zbir -d "$1" -v ON_ERROR_STOP=1 -qAtc "$2"
}

is_readable() {
  postgres pg_restore --list < "$1" > /dev/null 2>&1
}

remove_old_copies() {
  find backups -maxdepth 1 -type f -name "zbir-$1-*.dump" | sort -r | tail -n "+$((kept_copies + 1))" \
    | while read -r old_copy; do
      unlink "$old_copy"
    done
}

create() {
  local kind=$1 file
  file="backups/zbir-$kind-$(date -u +%Y%m%d-%H%M%S).dump"
  mkdir -p backups

  postgres pg_dump -U zbir -d zbir -Fc > backups/unfinished || fail "The backup failed."
  is_readable backups/unfinished || fail "The backup is not readable."
  mv backups/unfinished "$file"
  remove_old_copies "$kind"
  echo "Backup is saved: $file"
}

check_version() {
  local migration
  while read -r migration; do
    [ -f "$migrations/$migration.cs" ] \
      || fail "The backup is newer than the running version: $migration. The current data is not changed."
  done < <(sql "$restored_database" 'SELECT "MigrationId" FROM "__EFMigrationsHistory"' | tr -d '\r')
}

restore() {
  local file=$1 answer
  [ -f "$file" ] || fail "File $file is not found."
  is_readable "$file" || fail "File $file is not a readable backup. Nothing was changed."

  echo "Everything recorded after this backup will be replaced. A copy of the current data is saved first."
  read -r -p "Type yes to continue: " answer
  [ "$answer" = "yes" ] || fail "Cancelled."

  docker compose stop worker api
  trap 'docker compose up -d' EXIT
  create before-restore

  sql postgres "DROP DATABASE IF EXISTS $restored_database"
  sql postgres "CREATE DATABASE $restored_database"
  postgres pg_restore -U zbir -d "$restored_database" --no-owner --exit-on-error < "$file" \
    || fail "The backup is not restored. The current data is not changed."
  check_version
  POSTGRES_DATABASE=$restored_database docker compose run --rm --no-deps -T migrate
  POSTGRES_DATABASE=$restored_database docker compose run --rm --no-deps -T worker telegram restored

  sql postgres "DROP DATABASE zbir WITH (FORCE)"
  sql postgres "ALTER DATABASE $restored_database RENAME TO zbir"
  echo "Data is restored from $file."
}

schedule() {
  command -v crontab > /dev/null || fail "Install cron first."
  mkdir -p backups
  {
    crontab -l 2> /dev/null | grep -vF "./backup.sh create" || true
    echo "30 1 * * * cd '$PWD' && ./backup.sh create >> backups/backup.log 2>&1"
  } | crontab -
  echo "A backup will be created every night."
}

main() {
  cd "$(dirname "$0")"

  case "${1:-}" in
    create) create "${2:-daily}" ;;
    restore) [ -n "${2:-}" ] || fail "Usage: ./backup.sh restore <file>"; restore "$2" ;;
    schedule) schedule ;;
    *) fail "Usage: ./backup.sh create | restore <file> | schedule" ;;
  esac
  exit
}

main "$@"
