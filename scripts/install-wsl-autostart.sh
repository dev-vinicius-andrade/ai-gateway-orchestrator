#!/usr/bin/env sh
# Starts this project's existing podman-compose containers when Linux (WSL) boots.
# Installs a systemd unit plus a small helper that starts postgres, waits until it accepts
# connections (60 s at most), then starts api and web. Nothing else on the machine is
# started, and no container is created or recreated: run "podman-compose up -d" once first.
#
# Usage: sudo scripts/install-wsl-autostart.sh [project]              (default: aigw)
#        sudo scripts/install-wsl-autostart.sh --uninstall [project]
# Run it again to update the unit. The unit is aigw.service for the default project and
# aigw-<project>.service for any other. Needs systemd and rootful podman.
set -eu

usage() {
  echo "Usage: $0 [--uninstall] [project]" >&2
  exit 2
}

fail() {
  echo "$1" >&2
  exit 1
}

# The helper runs at boot, when /mnt may not be mounted, so it is installed on the Linux disk.
helper_text() {
  cat <<'HELPER'
#!/bin/sh
# Installed by scripts/install-wsl-autostart.sh (AI Gateway Orchestrator).
# Usage: <this file> <compose project>
set -eu

project=$1
wait_seconds=60

start() {
  if [ "$(podman container inspect --format '{{.State.Running}}' "$1")" = true ]; then
    echo "$1 is already running."
  else
    echo "Starting $1"
    podman start "$1"
  fi
}

postgres="${project}_postgres_1"
start "$postgres"

deadline=$(($(date +%s) + wait_seconds))
until timeout 5 podman exec "$postgres" pg_isready -q -h 127.0.0.1 -U aigateway; do
  if [ "$(date +%s)" -ge "$deadline" ]; then
    echo "$postgres was not ready after $wait_seconds s; api and web were not started." >&2
    exit 1
  fi
  sleep 1
done
echo "$postgres is ready."

start "${project}_api_1"
start "${project}_web_1"
HELPER
}

# KillMode=process: stopping the unit never kills what podman left running. Podman already
# puts containers in their own scopes; this also covers the cgroupfs cgroup manager.
unit_text() {
  cat <<UNIT
[Unit]
Description=Start the existing $project containers (AI Gateway Orchestrator)
Wants=network-online.target
After=network-online.target

[Service]
Type=oneshot
RemainAfterExit=yes
ExecStart=$helper $project
KillMode=process
TimeoutStartSec=180

[Install]
WantedBy=multi-user.target
UNIT
}

uninstall=false
if [ "${1:-}" = "--uninstall" ]; then
  uninstall=true
  shift
fi
[ $# -le 1 ] || usage
project=${1-aigw}
case $project in
  -*) usage ;;
  "" | *[!a-zA-Z0-9_-]*) fail "Invalid project name '$project': use only letters, digits, _ and -." ;;
esac

# Other projects get a prefix, so a project named like a system service cannot replace it.
if [ "$project" = aigw ]; then name=aigw; else name="aigw-$project"; fi
unit="/etc/systemd/system/$name.service"
helper="/usr/local/lib/$name-autostart.sh"

[ "$(id -u)" -eq 0 ] || fail "Run this script as root (sudo $0)."
[ -d /run/systemd/system ] ||
  fail "systemd is not running. In WSL, set systemd=true under [boot] in /etc/wsl.conf, then run 'wsl --shutdown' from Windows."

if [ "$uninstall" = true ]; then
  if [ ! -e "$unit" ] && [ ! -e "$helper" ]; then
    echo "$name.service is not installed."
    exit 0
  fi
  if [ -e "$unit" ]; then systemctl disable --now "$name.service"; fi
  rm -f "$unit" "$helper"
  systemctl daemon-reload
  echo "Removed $name.service. The containers were left as they are."
  exit 0
fi

command -v podman >/dev/null 2>&1 || fail "podman was not found."
for service in postgres api web; do
  podman container exists "${project}_${service}_1" ||
    fail "Container ${project}_${service}_1 does not exist. Create the stack first: podman-compose -p $project up -d --build"
done

mkdir -p /usr/local/lib
# Write next to the target and rename, so an interrupted run never leaves half a file.
trap 'rm -f "$helper.new" "$unit.new"' EXIT
helper_text >"$helper.new"
chmod 755 "$helper.new"
unit_text >"$unit.new"
chmod 644 "$unit.new"
mv -f "$helper.new" "$helper"
mv -f "$unit.new" "$unit"

systemctl daemon-reload
systemctl enable "$name.service"

echo "Installed $name.service: it starts the $project containers at the next boot."
echo "Try it now: systemctl start $name.service    Log: journalctl -u $name.service"
