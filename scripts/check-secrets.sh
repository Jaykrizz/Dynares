#!/usr/bin/env bash
# Looks for committed secrets in tracked files.
set -euo pipefail
cd "$(dirname "$0")/.."
pattern='-----BEGIN [A-Z ]*PRIVATE KEY-----|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{35}|gsk_[0-9A-Za-z]{40,}|sk-(proj-)?[0-9A-Za-z_-]{40,}|"(SigningKey|Password)": *"[^"]+"|Password=[^;"<$]{4,}'
status=0
if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  git grep -nIE -e "$pattern" -- . ':!scripts/check-secrets.sh' || status=$?
else
  grep -rnIE -e "$pattern" --exclude-dir=node_modules --exclude-dir=bin --exclude-dir=obj \
    --exclude-dir=dist --exclude-dir=.angular --exclude=check-secrets.sh . || status=$?
fi
if [[ $status -eq 0 ]]; then
  echo "Possible secrets found." >&2
  exit 1
elif [[ $status -ne 1 ]]; then
  exit "$status"
fi
echo "No committed secrets found."
