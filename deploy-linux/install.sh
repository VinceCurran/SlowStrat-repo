#!/usr/bin/env bash
# Build SlowStrat and install it as a systemd daemon with Postgres in Docker.
# Usage (from the repo root or anywhere):  sudo ./deploy-linux/install.sh
# Re-run to upgrade: it rebuilds, replaces the app and restarts the service.
# Needs: .NET 9 SDK, Docker Engine with the compose plugin, systemd.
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
docker compose version >/dev/null || { echo "Missing docker compose plugin" >&2; exit 1; }

# Service account
if ! id slowstrat >/dev/null 2>&1; then
  useradd --system --home-dir "$PREFIX" --shell /usr/sbin/nologin slowstrat
fi

# Framework-dependent build (needs the .NET 9 runtime on this host)
echo "Publishing app..."
BUILD_DIR="$(mktemp -d)"
trap 'rm -rf "$BUILD_DIR"' EXIT
dotnet publish "$REPO_DIR/code/SlackStrategyGame.csproj" -c Release -o "$BUILD_DIR"

install -d -m 755 "$PREFIX" "$PREFIX/deploy"
rm -rf "$PREFIX/app.new"
cp -r "$BUILD_DIR" "$PREFIX/app.new"
chown -R root:root "$PREFIX/app.new"
chmod -R go-w "$PREFIX/app.new"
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

install -m 644 "$SCRIPT_DIR/slowstrat-db.service" /etc/systemd/system/slowstrat-db.service
install -m 644 "$SCRIPT_DIR/slowstrat.service" /etc/systemd/system/slowstrat.service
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
