#!/usr/bin/env bash
# Automated PostgreSQL compressed backup streamed directly to Amazon S3 (zero /tmp tmpfs RAM usage).
# Schedule via ec2-user crontab, e.g.:
#   0 4 * * * /opt/stock-email-system/deploy/ec2/pg-backup-s3.sh >> /opt/stock-email-system/logs/pg-backup-s3.log 2>&1

set -euo pipefail

export PATH="/usr/local/bin:/usr/bin:/bin:${PATH:-}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/../.." && pwd)"
ENV_FILE="${ENV_FILE:-${ROOT_DIR}/.env}"

# Read ONLY backup-relevant keys from .env so SES AWS_ACCESS_KEY_ID/AWS_SECRET_ACCESS_KEY
# never override the EC2 IAM Instance Profile role used for S3 uploads.
read_env_key() {
    local key="$1"
    if [[ -f "${ENV_FILE}" ]]; then
        local line
        line="$(grep -E "^[[:space:]]*${key}=" "${ENV_FILE}" | tail -n 1 || true)"
        if [[ -n "${line}" ]]; then
            local val="${line#*=}"
            val="${val%$'\r'}"
            val="${val#\"}"
            val="${val%\"}"
            val="${val#\'}"
            val="${val%\'}"
            printf '%s' "${val}"
        fi
    fi
}

POSTGRES_USER="${POSTGRES_USER:-$(read_env_key POSTGRES_USER)}"
POSTGRES_DB="${POSTGRES_DB:-$(read_env_key POSTGRES_DB)}"
S3_BACKUP_BUCKET="${S3_BACKUP_BUCKET:-$(read_env_key S3_BACKUP_BUCKET)}"
PG_CONTAINER_NAME="${PG_CONTAINER_NAME:-$(read_env_key PG_CONTAINER_NAME)}"

POSTGRES_DB="${POSTGRES_DB:-stock_email_db_prod}"
PG_CONTAINER_NAME="${PG_CONTAINER_NAME:-stock_email_prod_postgres}"

: "${POSTGRES_USER:?POSTGRES_USER must be set in environment or ${ENV_FILE}}"
: "${S3_BACKUP_BUCKET:?S3_BACKUP_BUCKET must be set in environment or ${ENV_FILE} (e.g. s3://my-stock-email-backups/postgres)}"

# Ensure aws CLI uses the EC2 IAM Instance Profile (unless explicitly opted out via USE_STATIC_AWS_CREDS=true)
if [[ "${USE_STATIC_AWS_CREDS:-false}" != "true" ]]; then
    unset AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY AWS_SESSION_TOKEN
fi

TIMESTAMP_UTC="$(date -u +"%Y%m%dT%H%M%SZ")"
S3_DESTINATION="${S3_BACKUP_BUCKET%/}/${POSTGRES_DB}-${TIMESTAMP_UTC}.sql.gz"

echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] Streaming pg_dump for database '${POSTGRES_DB}' from '${PG_CONTAINER_NAME}' to ${S3_DESTINATION}..."

docker exec "${PG_CONTAINER_NAME}" \
    pg_dump -U "${POSTGRES_USER}" -d "${POSTGRES_DB}" --no-owner --no-privileges \
    | gzip -9 \
    | aws s3 cp - "${S3_DESTINATION}" --sse AES256

echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] Backup completed successfully: ${S3_DESTINATION}"
