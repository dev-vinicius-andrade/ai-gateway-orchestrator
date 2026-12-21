#!/usr/bin/env sh
# Restores a folder written by scripts/backup.sh: the Data Protection key ring first, then
# the database. Everything currently stored (gateways, admin, keys, history, sessions) is
# replaced by the backup's content.
#
# Usage: scripts/restore.sh <backup-dir> [--yes]
# Run from the repository root with the stack up (postgres and api running). Same COMPOSE
# override as backup.sh. Steps: copy the key ring into the api container, stop the api,
# restore the database with pg_restore --clean, start the api again.
set -eu

backup=${1:-}
if [ -z "$backup" ] || [ ! -s "$backup/database.dump" ] || [ ! -s "$backup/dpkeys.tar.gz" ]; then
  echo "Usage: scripts/restore.sh <backup-dir> [--yes]  (the folder must hold database.dump and dpkeys.tar.gz)" >&2
  exit 2
fi

if [ -z "${COMPOSE:-}" ]; then
  if command -v docker >/dev/null 2>&1; then COMPOSE="docker compose"; else COMPOSE="podman-compose"; fi
fi

if [ "${2:-}" != "--yes" ]; then
  printf 'This replaces ALL current gateway data with %s. Type "restore" to continue: ' "$backup"
  read -r answer
  [ "$answer" = "restore" ] || { echo "Cancelled."; exit 1; }
fi

echo "Restoring the key ring..."
# shellcheck disable=SC2086
$COMPOSE exec -T api sh -c 'rm -f /keys/*.xml && tar xzf - -C /keys' <"$backup/dpkeys.tar.gz"

echo "Stopping the api and restoring the database..."
# shellcheck disable=SC2086
$COMPOSE stop api
# shellcheck disable=SC2086
$COMPOSE exec -T postgres pg_restore -U aigateway -d aigateway --clean --if-exists --no-owner --exit-on-error <"$backup/database.dump"

echo "Starting the api..."
# shellcheck disable=SC2086
$COMPOSE start api
echo "Restore complete. Admin sessions from before the backup may need to sign in again."
