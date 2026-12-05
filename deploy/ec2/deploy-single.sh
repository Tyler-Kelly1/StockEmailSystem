#!/usr/bin/env bash
# Safe, idempotent single-EC2 deployment script for StockEmailSystem V3.
# Pulls prebuilt GHCR images, starts PostgreSQL, runs explicit EF Core migrations (--migrate-only),
# updates the stack, and prunes dangling images to protect EBS disk space.
#
# Usage (from /opt/stock-email-system):
#   ./deploy/ec2/deploy-single.sh
# To scale JobWorker replicas permanently, update JOB_WORKER_REPLICAS in .env and re-run this script.

{
set -euo pipefail

export PATH="/usr/local/bin:/usr/bin:/bin:${PATH:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/../.." && pwd)"
COMPOSE_FILE="${SCRIPT_DIR}/docker-compose.single.yml"
ENV_FILE="${ROOT_DIR}/.env"

if [[ ! -f "${ENV_FILE}" ]]; then
    echo "ERROR: ${ENV_FILE} not found. Create and chmod 600 ${ENV_FILE} before deploying." >&2
    exit 1
fi

cd "${ROOT_DIR}"

echo "[deploy] 1/6 Pulling latest compose & nginx configs from git..."
git pull --ff-only

echo "[deploy] 2/6 Pulling prebuilt container images from GHCR..."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" pull

echo "[deploy] 3/6 Ensuring PostgreSQL 17 is running and healthy..."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" up -d --wait postgres

echo "[deploy] 4/6 Applying explicit PostgreSQL EF Core migrations (--migrate-only)..."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" run --rm --no-deps web-api --migrate-only

echo "[deploy] 5/6 Bringing up full StockEmailSystem V3 stack..."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" up -d --wait

echo "[deploy] 6/6 Pruning dangling images to protect EBS disk space..."
docker image prune -f

echo "[deploy] Deployment succeeded! Current container status:"
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" ps
exit 0
}
