# Shared MySQL connection settings for the backup scripts.
# Credentials come from MYSQL_DEFAULTS_FILE, or from DB_HOST, DB_PORT, DB_USER, and DB_PASSWORD.

DB_NAME="${DB_NAME:-dynares}"
BACKUP_DIR="${BACKUP_DIR:-./backups}"

if [[ ! "$DB_NAME" =~ ^[A-Za-z0-9_]+$ ]]; then
  echo "DB_NAME may contain only letters, numbers, and underscores." >&2
  exit 2
fi

umask 077
if [[ -n "${MYSQL_DEFAULTS_FILE:-}" ]]; then
  CONN_FILE="$MYSQL_DEFAULTS_FILE"
else
  CONN_FILE="$(mktemp)"
  trap 'rm -f "$CONN_FILE"' EXIT
  {
    echo "[client]"
    echo "host=${DB_HOST:-127.0.0.1}"
    echo "port=${DB_PORT:-3306}"
    echo "user=${DB_USER:-dynares}"
    if [[ -n "${DB_PASSWORD:-}" ]]; then
      escaped="${DB_PASSWORD//\\/\\\\}"
      echo "password=\"${escaped//\"/\\\"}\""
    fi
  } > "$CONN_FILE"
fi

sql() {
  mysql --defaults-extra-file="$CONN_FILE" --batch --skip-column-names "$@"
}
