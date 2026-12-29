#!/usr/bin/env bash
# Backs up DB_NAME, restores it into RESTORE_DB, and checks that every table matches.
set -euo pipefail
dir="$(dirname "$0")"
source "$dir/common.sh"

RESTORE_DB="${RESTORE_DB:-${DB_NAME}_restore_check}"
if [[ "$RESTORE_DB" == "$DB_NAME" || ! "$RESTORE_DB" =~ ^[A-Za-z0-9_]+$ ]]; then
  echo "RESTORE_DB must differ from DB_NAME." >&2
  exit 2
fi

existing="$(sql -e "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = '$RESTORE_DB'")"
if [[ "$existing" != "0" ]]; then
  echo "$RESTORE_DB already has tables. Choose an empty database." >&2
  exit 2
fi

work="$(mktemp -d)"
cleanup() {
  sql -e "DROP DATABASE IF EXISTS \`$RESTORE_DB\`" || true
  rm -rf "$work"
  [[ -n "${MYSQL_DEFAULTS_FILE:-}" ]] || rm -f "$CONN_FILE"
}
trap cleanup EXIT

file="$(BACKUP_DIR="$work" "$dir/backup.sh")"
DB_NAME="$RESTORE_DB" "$dir/restore.sh" "$file"

tables="$(sql -e "SELECT table_name FROM information_schema.tables WHERE table_schema = '$DB_NAME' ORDER BY table_name")"
restored="$(sql -e "SELECT table_name FROM information_schema.tables WHERE table_schema = '$RESTORE_DB' ORDER BY table_name")"
if [[ -z "$tables" || "$tables" != "$restored" ]]; then
  echo "The restored tables do not match." >&2
  exit 1
fi

count=0
while read -r table; do
  a="$(sql -e "SELECT COUNT(*) FROM \`$DB_NAME\`.\`$table\`")"
  b="$(sql -e "SELECT COUNT(*) FROM \`$RESTORE_DB\`.\`$table\`")"
  if [[ "$a" != "$b" ]]; then
    echo "$table has $a rows but the restore has $b." >&2
    exit 1
  fi
  count=$((count + 1))
done <<< "$tables"

echo "Restore check passed for $count tables."
