#!/usr/bin/env sh
# Backs up the two things a restore needs, into one timestamped folder:
#   database.dump  PostgreSQL custom-format dump (gateways, keys, history, sessions)
#   dpkeys.tar.gz  the Data Protection key ring; without it the stored gateway
#                  credentials cannot be decrypted, so always keep both together.
#
# Usage: scripts/backup.sh [output-dir]          (default: ./backups)
# Run from the repository root while the stack is up. The compose command defaults to
# "docker compose" (or "podman-compose" when docker is missing); override it with
# COMPOSE, e.g. COMPOSE="podman-compose -p aigw" or
# COMPOSE="docker compose -f docker-compose.yml -f docker-compose.prod.yml".
set -eu

if [ -z "${COMPOSE:-}" ]; then
  if command -v docker >/dev/null 2>&1; then COMPOSE="docker compose"; else COMPOSE="podman-compose"; fi
fi

out_root=${1:-./backups}
stamp=$(date -u +%Y%m%dT%H%M%SZ)
out="$out_root/aigw-$stamp"
mkdir -p "$out"
chmod 700 "$out"

echo "Backing up to $out using: $COMPOSE"

# shellcheck disable=SC2086
$COMPOSE exec -T postgres pg_dump -U aigateway -d aigateway --format=custom --no-owner >"$out/database.dump"
# shellcheck disable=SC2086
$COMPOSE exec -T api tar czf - -C /keys . >"$out/dpkeys.tar.gz"

for file in database.dump dpkeys.tar.gz; do
  if [ ! -s "$out/$file" ]; then
    echo "Backup failed: $out/$file is empty." >&2
    exit 1
  fi
done
chmod 600 "$out"/*

echo "Done:"
ls -l "$out"
echo "Store this folder somewhere safe: the key ring decrypts every saved provider credential."
