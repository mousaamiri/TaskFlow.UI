#!/usr/bin/env bash
# Bring up the full local TaskFlow environment (SQL Server + Mailpit + API + UI) with Docker Compose.
# - Fetches the backend at the verified commit (unless TASKFLOW_SOURCE is set).
# - On first run only, generates local secrets/certs into .secrets/ and .env (git-ignored).
# - Later runs reuse them; secrets are never printed.
# Requires: git, docker with compose v2, openssl.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
SECRETS_DIR="$REPO_ROOT/.secrets"
CERTS_DIR="$SECRETS_DIR/certs"
ENV_FILE="$REPO_ROOT/.env"
NO_UP="${1:-}"

rand_b64url() { openssl rand -base64 "$1" | tr -d '=\n' | tr '+/' '-_'; }

new_cert() {
  local name="$1"
  printf 'subjectAltName=DNS:%s,DNS:localhost\n' "$name" > "$CERTS_DIR/$name.ext"
  openssl req -newkey rsa:2048 -nodes -keyout "$CERTS_DIR/$name.key" -out "$CERTS_DIR/$name.csr" -subj "/CN=$name"
  openssl x509 -req -in "$CERTS_DIR/$name.csr" -CA "$CERTS_DIR/ca.crt" -CAkey "$CERTS_DIR/ca.key" \
    -CAcreateserial -out "$CERTS_DIR/$name.crt" -days 825 -extfile "$CERTS_DIR/$name.ext"
  rm -f "$CERTS_DIR/$name.csr" "$CERTS_DIR/$name.ext"
}

init_secrets() {
  if [[ -f "$ENV_FILE" ]]; then
    echo "Using existing .env and .secrets (not regenerating secrets)."
    return
  fi
  command -v openssl >/dev/null 2>&1 || { echo "openssl is required." >&2; exit 1; }
  mkdir -p "$CERTS_DIR"
  echo "Generating local secrets and certificates (first run only)..."

  local sql_password api_pw ui_pw
  sql_password="$(rand_b64url 24)Aa1!"
  api_pw="$(rand_b64url 18)"
  ui_pw="$(rand_b64url 18)"

  openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out "$SECRETS_DIR/jwt_private.pem"
  openssl pkey -in "$SECRETS_DIR/jwt_private.pem" -pubout -out "$SECRETS_DIR/jwt_public.pem"

  openssl req -x509 -newkey rsa:2048 -nodes -keyout "$CERTS_DIR/ca.key" -out "$CERTS_DIR/ca.crt" \
    -days 825 -subj "/CN=TaskFlow Local Dev CA"
  new_cert api
  new_cert ui
  new_cert mailpit

  openssl pkcs12 -export -out "$CERTS_DIR/api.pfx" -inkey "$CERTS_DIR/api.key" -in "$CERTS_DIR/api.crt" \
    -certfile "$CERTS_DIR/ca.crt" -passout "pass:$api_pw"
  openssl pkcs12 -export -out "$CERTS_DIR/ui.pfx" -inkey "$CERTS_DIR/ui.key" -in "$CERTS_DIR/ui.crt" \
    -certfile "$CERTS_DIR/ca.crt" -passout "pass:$ui_pw"

  local private_pem public_pem
  private_pem="$(awk '{printf "%s\\n", $0}' "$SECRETS_DIR/jwt_private.pem")"
  public_pem="$(awk '{printf "%s\\n", $0}' "$SECRETS_DIR/jwt_public.pem")"

  {
    echo "SQL_SA_PASSWORD=$sql_password"
    echo "JWT_ACTIVE_KEY_ID=taskflow-local-1"
    echo "JWT_PRIVATE_KEY_PEM='$private_pem'"
    echo "JWT_PUBLIC_KEY_PEM='$public_pem'"
    echo "API_CERT_PASSWORD=$api_pw"
    echo "UI_CERT_PASSWORD=$ui_pw"
    echo "TASKFLOW_TIMEZONE=Asia/Tehran"
  } > "$ENV_FILE"
  echo "Secrets written to .secrets/ and .env (git-ignored). They will not be printed."
}

command -v docker >/dev/null 2>&1 || { echo "Docker is required." >&2; exit 1; }

bash "$SCRIPT_DIR/fetch-backend.sh"
init_secrets

if [[ "$NO_UP" == "--no-up" ]]; then
  echo "Secrets ready. Skipping compose up because --no-up was given."
  exit 0
fi

cd "$REPO_ROOT"
docker compose -f compose.full.yaml --env-file .env up -d --build

cat <<'EOF'

TaskFlow local environment is starting:
  UI (HTTPS):      https://localhost:8443
  Mailpit (HTTP):  http://localhost:8025
  API is internal only (not published to the host).

The UI and API use a local CA at .secrets/certs/ca.crt.
Trust that CA manually if you want a clean HTTPS browser session (the scripts never add it for you).
First login: register an account, confirm email via Mailpit, then run the one-time bootstrap:
  docker compose -f compose.full.yaml exec api dotnet TaskFlow.API.dll --bootstrap-superadmin <verified-email>
EOF
