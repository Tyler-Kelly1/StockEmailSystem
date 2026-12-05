#!/usr/bin/env bash
# Automated PostgreSQL compressed backup to Amazon S3 for EC2 #1.
# Schedule via cron, e.g.:
#   0 4 * * * /opt/stock-email-system/deploy/ec2/pg-backup-s3.sh >> /var/log/pg-backup-s3.log 2>&1

set -euo pipefail

: "${POSTGRES_USER:?POSTGRES_USER must be set}"
: "${POSTGRES_DB:=stock_email_db_prod}"
: "${S3_BACKUP_BUCKET:?S3_BACKUP_BUCKET must be set (e.g. s3://my-stock-email-backups/postgres)}"
: "${PG_CONTAINER_NAME:=stock_email_prod_postgres}"

TIMESTAMP_UTC="$(date -u +"%Y%m%dT%H%M%SZ")"
BACKUP_FILE="/tmp/${POSTGRES_DB}-${TIMESTAMP_UTC}.sql.gz"
S3_DESTINATION="${S3_BACKUP_BUCKET%/}/${POSTGRES_DB}-${TIMESTAMP_UTC}.sql.gz"

cleanup() {
    rm -f "${BACKUP_FILE}"
}
trap cleanup EXIT

echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] Starting pg_dump for database '${POSTGRES_DB}'..."

docker exec "${PG_CONTAINER_NAME}" \
    pg_dump -U "${POSTGRES_USER}" -d "${POSTGRES_DB}" --no-owner --no-privileges \
    | gzip -9 > "${BACKUP_FILE}"

echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] Uploading backup to ${S3_DESTINATION}..."

aws s3 cp "${BACKUP_FILE}" "${S3_DESTINATION}" --sse AES256

echo "[$(date -u +"%Y-%m-%dT%H:%M:%SZ")] Backup completed successfully: ${S3_DESTINATION}"
