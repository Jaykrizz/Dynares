#!/usr/bin/env bash
# Restores a backup into DB_NAME. Refuses to overwrite existing tables unless FORCE=1.
set -euo pipefail
source "$(dirname "$0")/common.sh"

file="${1:?Usage: DB_NAME=target restore.sh backup.sql.gz}"
if [[ ! -f "$file" || ! -f "$file.sha256" ]]; then
  echo "The backup or its checksum file is missing." >&2
  exit 1
fi

(cd "$(dirname "$file")" && sha256sum --check --status "$(basename "$file").sha256") || {
  echo "The backup checksum does not match." >&2
  exit 1
}
gzip -t "$file"

sql -e "CREATE DATABASE IF NOT EXISTS \`$DB_NAME\` CHARACTER SET utf8mb4"
tables="$(sql -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = '$DB_NAME'")"
if [[ "$tables" != "0" ]]; then
  if [[ "${FORCE:-}" != "1" ]]; then
    echo "$DB_NAME already has $tables tables. Set FORCE=1 to replace them." >&2
    exit 1
  fi
  sql -e "DROP DATABASE \`$DB_NAME\`; CREATE DATABASE \`$DB_NAME\` CHARACTER SET utf8mb4"
fi

gzip -dc "$file" | sql "$DB_NAME"
echo "Restored $file into $DB_NAME."
