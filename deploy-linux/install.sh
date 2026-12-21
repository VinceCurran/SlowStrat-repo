#!/usr/bin/env bash
# Build SlowStrat and install it as a systemd daemon with Postgres in Docker.
# Usage (from the repo root or anywhere):  sudo ./deploy-linux/install.sh
# Re-run to upgrade: it rebuilds, replaces the app and restarts the service.
# Needs: .NET SDK 9 or newer, Docker Engine (or moby-engine) with Compose v2, systemd.
# Works on Debian/Ubuntu and Fedora/RHEL (SELinux enforcing is fine).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_DIR="$(dirname "$SCRIPT_DIR")"
PREFIX=/opt/slowstrat
CONF_DIR=/etc/slowstrat
ENV_FILE="$CONF_DIR/slowstrat.env"

if [[ $EUID -ne 0 ]]; then
  echo "Run as root (sudo $0)" >&2
  exit 1
fi

for cmd in dotnet docker systemctl; do
  command -v "$cmd" >/dev/null || { echo "Missing $cmd" >&2; exit 1; }
done
# Compose v2 is "docker compose" (plugin) on Debian/Ubuntu/Docker CE and may be
# the standalone "docker-compose" binary on Fedora/RHEL. Use whichever exists.
if docker compose version >/dev/null 2>&1; then
  COMPOSE="$(command -v docker) compose"
elif command -v docker-compose >/dev/null && docker-compose version 2>/dev/null | grep -q 'v2'; then
  COMPOSE="$(command -v docker-compose)"
else
  echo "Missing Docker Compose v2 (docker compose plugin or docker-compose v2)" >&2
  exit 1
fi
systemctl is-active --quiet docker || { echo "Docker isn't running: sudo systemctl enable --now docker" >&2; exit 1; }

case "$(uname -m)" in
  x86_64) RID=linux-x64 ;;
  aarch64|arm64) RID=linux-arm64 ;;
  *) echo "Unsupported CPU architecture $(uname -m)" >&2; exit 1 ;;
esac

# Service account
if ! id slowstrat >/dev/null 2>&1; then
  useradd --system --home-dir "$PREFIX" --shell /usr/sbin/nologin slowstrat
fi

# Self-contained build: bundles the .NET 9 runtime, so any .NET SDK 9 or newer
# can build it and the host needs no separate .NET runtime.
echo "Publishing app..."
BUILD_DIR="$(mktemp -d)"
trap 'rm -rf "$BUILD_DIR"' EXIT
dotnet publish "$REPO_DIR/code/SlackStrategyGame.csproj" -c Release -r "$RID" --self-contained true -o "$BUILD_DIR"

install -d -m 755 "$PREFIX" "$PREFIX/deploy"
rm -rf "$PREFIX/app.new"
cp -r "$BUILD_DIR" "$PREFIX/app.new"
chown -R root:root "$PREFIX/app.new"
chmod -R u=rwX,go=rX "$PREFIX/app.new"   # mktemp dirs are 700; the service user needs read+exec
chmod 755 "$PREFIX/app.new/SlackStrategyGame"
rm -rf "$PREFIX/app.old"
[[ -d "$PREFIX/app" ]] && mv "$PREFIX/app" "$PREFIX/app.old"
mv "$PREFIX/app.new" "$PREFIX/app"

install -m 644 "$SCRIPT_DIR/docker-compose.yml" "$PREFIX/deploy/docker-compose.yml"

# Config. A filled-in file is never overwritten. A missing, empty or incomplete
# one (for example created by hand with touch) is replaced from the template;
# a non-empty one is backed up first.
install -d -m 750 -o root -g slowstrat "$CONF_DIR"
REQUIRED_KEYS=(SLACK_BOT_TOKEN SLACK_APP_TOKEN POSTGRES_PASSWORD ConnectionStrings__GameEvents EventStore)
env_complete() {
  local key
  for key in "${REQUIRED_KEYS[@]}"; do
    grep -Eq "^${key}=.+" "$ENV_FILE" || return 1
  done
}
if [[ ! -f "$ENV_FILE" ]] || ! env_complete; then
  if [[ -s "$ENV_FILE" ]]; then
    backup="$ENV_FILE.bak.$(date +%Y%m%d%H%M%S)"
    cp -p "$ENV_FILE" "$backup"
    echo "$ENV_FILE was incomplete; saved it as $backup and rewrote it from the template."
  fi
  install -m 640 -o root -g slowstrat -T "$SCRIPT_DIR/slowstrat.env.example" "$ENV_FILE"
  pw="$(head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9')"
  sed -i "s/POSTGRES_PASSWORD=REPLACE_ME/POSTGRES_PASSWORD=$pw/; s/Password=REPLACE_ME/Password=$pw/" "$ENV_FILE"
  echo "Created $ENV_FILE with a random database password."
  NEW_CONFIG=1
fi

sed "s|@COMPOSE@|$COMPOSE|g" "$SCRIPT_DIR/slowstrat-db.service" > /etc/systemd/system/slowstrat-db.service
chmod 644 /etc/systemd/system/slowstrat-db.service
install -m 644 "$SCRIPT_DIR/slowstrat.service" /etc/systemd/system/slowstrat.service

# SELinux (Fedora/RHEL): give everything we installed its default labels, so
# systemd can read the env file and run the app even if a file was moved in
# from a home directory.
if command -v restorecon >/dev/null; then
  restorecon -RF "$PREFIX" "$CONF_DIR" /etc/systemd/system/slowstrat-db.service /etc/systemd/system/slowstrat.service || true
fi
systemctl daemon-reload
systemctl enable slowstrat-db.service slowstrat.service

if [[ -n "${NEW_CONFIG:-}" ]] || grep -q 'REPLACE_ME' "$ENV_FILE" || ! env_complete; then
  echo
  echo "Next: put your Slack tokens in $ENV_FILE, then run:"
  echo "  sudo systemctl start slowstrat"
  exit 0
fi

systemctl restart slowstrat-db.service
systemctl restart slowstrat.service
echo "SlowStrat restarted. Logs: journalctl -u slowstrat -f"
