#!/bin/bash
set -euo pipefail

# ── Install OCI CLI (needed to fetch secrets from Vault) ─────────────────────
apt-get update -y
apt-get install -y curl unzip python3 python3-pip jq

pip3 install oci-cli --quiet

# ── Fetch Slack tokens from OCI Vault ────────────────────────────────────────
# The instance uses its instance principal (no credentials needed on the VM)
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

# Wait for k3s to be ready
until kubectl get nodes 2>/dev/null | grep -q " Ready"; do
  sleep 3
done

# ── Create the Kubernetes secret with real token values ───────────────────────
kubectl create secret generic slack-secrets \
  --from-literal=bot-token="$BOT_TOKEN" \
  --from-literal=app-token="$APP_TOKEN" \
  --dry-run=client -o yaml | kubectl apply -f -

# Clear tokens from memory
unset BOT_TOKEN APP_TOKEN

# ── Apply the deployment ──────────────────────────────────────────────────────
cat <<EOF | kubectl apply -f -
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
EOF
