# Running SlowStrat as a Linux daemon

This variant runs the bot directly on a Linux host as a **systemd service**, with
**Postgres in a local Docker container**. No Kubernetes, no cloud services.

```
systemd
 ├── slowstrat-db.service  → docker compose up (postgres:16-alpine, 127.0.0.1:5432, named volume)
 └── slowstrat.service     → /opt/slowstrat/app/SlackStrategyGame  (Type=notify, runs as user "slowstrat")
                              reads /etc/slowstrat/slowstrat.env
```

## Requirements

- A systemd-based distro. Tested targets: Ubuntu 24.04 and Fedora (SELinux enforcing is fine).
- .NET SDK 9 or newer, to build. The app is published self-contained, so the host needs no .NET runtime.
- Docker with Compose v2 (`docker compose` plugin or the `docker-compose` v2 binary).

Fedora:

```bash
sudo dnf install -y moby-engine docker-compose git dotnet-sdk-10.0   # or dotnet-sdk-9.0
sudo systemctl enable --now docker
```

Ubuntu 24.04:

```bash
sudo apt install -y docker.io docker-compose-v2 git software-properties-common
sudo systemctl enable --now docker
sudo add-apt-repository -y ppa:dotnet/backports && sudo apt install -y dotnet-sdk-9.0
```

Install .NET system-wide (as above), not just in `~/.dotnet`, because the script runs under `sudo`.

## Install

```bash
git clone https://github.com/VinceCurran/SlowStrat-repo.git
cd SlowStrat-repo
sudo ./deploy-linux/install.sh
```

The first run:

1. Creates a `slowstrat` system user.
2. Publishes the app (self-contained) to `/opt/slowstrat/app`.
3. Copies `docker-compose.yml` to `/opt/slowstrat/deploy`.
4. Creates `/etc/slowstrat/slowstrat.env` from `slowstrat.env.example`, with a random database password already filled in.
5. Installs and enables both systemd units.

Then add your Slack tokens and start it:

```bash
sudo nano /etc/slowstrat/slowstrat.env    # SLACK_BOT_TOKEN, SLACK_APP_TOKEN, TimeMultiplier
sudo systemctl start slowstrat            # also starts slowstrat-db
```

## Day to day

| Task | Command |
|---|---|
| Logs | `journalctl -u slowstrat -f` |
| Status | `systemctl status slowstrat slowstrat-db` |
| Restart | `sudo systemctl restart slowstrat` |
| Upgrade | `git pull && sudo ./deploy-linux/install.sh` |
| psql | `docker exec -it slowstrat-postgres psql -U slowstrat` |
| Backup | `docker exec slowstrat-postgres pg_dump -U slowstrat slowstrat > slowstrat.sql` |
| Reset game (deletes all data) | `sudo systemctl stop slowstrat slowstrat-db && docker volume rm slowstrat_slowstrat-pgdata` |

Re-running `install.sh` never overwrites `/etc/slowstrat/slowstrat.env`. The previous
build is kept in `/opt/slowstrat/app.old`.

## Notes

- Postgres only listens on `127.0.0.1`. Change `POSTGRES_PORT` in the env file if 5432 is taken,
  and update the port in `ConnectionStrings__GameEvents` to match.
- `POSTGRES_PASSWORD` is only applied when the data volume is first created. To change it later,
  run `ALTER USER slowstrat PASSWORD '...'` in psql and update both lines in the env file.
- The bot uses Slack Socket Mode (outbound websocket), so no inbound ports need opening.
- Tables are created on first start (`EnsureCreated`), and the app retries transient DB errors.
