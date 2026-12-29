#!/usr/bin/env bash
# Writes a compressed, checksummed backup of the DynaRes database and removes old ones.
set -euo pipefail
source "$(dirname "$0")/common.sh"

RETENTION_DAYS="${RETENTION_DAYS:-30}"
mkdir -p "$BACKUP_DIR"

name="$DB_NAME-$(date -u +%Y%m%dT%H%M%SZ).sql.gz"
file="$BACKUP_DIR/$name"
tmp="$file.partial"

mysqldump --defaults-extra-file="$CONN_FILE" \
  --single-transaction --quick --routines --triggers --no-tablespaces \
  --set-gtid-purged=OFF --default-character-set=utf8mb4 \
  "$DB_NAME" | gzip -9 > "$tmp" || {
  rm -f "$tmp"
  echo "The backup failed." >&2
  exit 1
}

if ! gzip -dc "$tmp" | tail -n 1 | grep -q "Dump completed"; then
  rm -f "$tmp"
  echo "The backup is incomplete." >&2
  exit 1
fi

mv "$tmp" "$file"
(cd "$BACKUP_DIR" && sha256sum "$name" > "$name.sha256")

find "$BACKUP_DIR" -maxdepth 1 -type f -name "$DB_NAME-*.sql.gz*" -mtime +"$RETENTION_DAYS" -delete

echo "$file"
