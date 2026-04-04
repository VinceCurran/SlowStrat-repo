pppppppppppppppppppppppppppppppppppppppppppppppppp9#!/bin/bash
set -euo pipefail

# ── Install OCI CLI (needed to fetch secrets from Vault) ─────────────────────
apt-get update -y
apt-get install -y curl unzip python3 python3-pip jq

pip3 install oci-cli --quiet

# ── Fetch Slack tokens from OCI Vault ────────────────────────────────────────
REGION="${region}"
BOT_TOKEN=$(oci secrets secret-bundle get \
  --secret-id "${bot_token_secret_ocid}" \
  --auth instance_principal \
  --region "$REGION" \
  --query 'data."secret-bundle-content".content' \
  --raw-output | base64 -d)

APP_TOKEN=$(oci secrets secret-bundle get \
  --secret-id "${app_token_secret_ocid}" \
  --auth instance_principal \
  --region "$REGION" \
  --query 'data."secret-bundle-content".content' \
  --raw-output | base64 -d)

# ── Install k3s ──────────────────────────────────────────────────────────────
curl -sfL https://get.k3s.io | INSTALL_K3S_EXEC="--disable=traefik" sh -

until kubectl get nodes 2>/dev/null | grep -q " Ready"; do
  sleep 3
done

# ── Create Slack secret ───────────────────────────────────────────────────────
kubectl create secret generic slack-secrets \
  --from-literal=bot-token="$BOT_TOKEN" \
  --from-literal=app-token="$APP_TOKEN" \
  --dry-run=client -o yaml | kubectl apply -f -

unset BOT_TOKEN APP_TOKEN

# ── Create Postgres credentials secret ───────────────────────────────────────
PG_PASSWORD=$(openssl rand -base64 32 | tr -dc 'a-zA-Z0-9' | head -c 32)
PG_CONN="Host=postgres;Database=slowstrat;Username=slowstrat;Password=$PG_PASSWORD"

kubectl create secret generic postgres-credentials \
  --from-literal=password="$PG_PASSWORD" \
  --from-literal=connection-string="$PG_CONN" \
  --dry-run=client -o yaml | kubectl apply -f -

unset PG_PASSWORD PG_CONN

# ── Apply manifests ───────────────────────────────────────────────────────────
kubectl apply -f - <<EOF
apiVersion: apps/v1
kind: StatefulSet
metadata:
  name: postgres
spec:
  selector:
    matchLabels:
      app: postgres
  serviceName: postgres
  replicas: 1
  template:
    metadata:
      labels:
        app: postgres
    spec:
      containers:
      - name: postgres
        image: postgres:16-alpine
        env:
        - name: POSTGRES_DB
          value: slowstrat
        - name: POSTGRES_USER
          value: slowstrat
        - name: POSTGRES_PASSWORD
          valueFrom:
            secretKeyRef:
              name: postgres-credentials
              key: password
        ports:
        - containerPort: 5432
        volumeMounts:
        - name: data
          mountPath: /var/lib/postgresql/data
  volumeClaimTemplates:
  - metadata:
      name: data
    spec:
      accessModes: ["ReadWriteOnce"]
      resources:
        requests:
          storage: 10Gi
---
apiVersion: v1
kind: Service
metadata:
  name: postgres
spec:
  selector:
    app: postgres
  ports:
  - port: 5432
    targetPort: 5432
  clusterIP: None
---
apiVersion: apps/v1
kind: Deployment
metadata:
  name: strategy-game-bot
spec:
  replicas: 1
  selector:
    matchLabels:
      app: strategy-game
  template:
    metadata:
      labels:
        app: strategy-game
    spec:
      containers:
      - name: strategy-game
        image: ${container_image}
        env:
        - name: SLACK_BOT_TOKEN
          valueFrom:
            secretKeyRef:
              name: slack-secrets
              key: bot-token
        - name: SLACK_APP_TOKEN
          valueFrom:
            secretKeyRef:
              name: slack-secrets
              key: app-token
        - name: EventStore
          value: "Postgres"
        - name: ConnectionStrings__GameEvents
          valueFrom:
            secretKeyRef:
              name: postgres-credentials
              key: connection-string
EOF
