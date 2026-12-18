#!/usr/bin/env bash
set -euo pipefail

# Backup compactado do PostgreSQL (mantém os últimos 7 backups em ./backups/)
REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_DIR"

if [ -f .env ]; then
    set -a
    # shellcheck disable=SC1091
    source .env
    set +a
fi

PG_USER="${POSTGRES_USER:-exegesis}"
PG_DB="${POSTGRES_DB:-greek_nt}"
BACKUP_DIR="$REPO_DIR/backups"
mkdir -p "$BACKUP_DIR"

TS="$(date +%Y%m%d_%H%M%S)"
OUT_FILE="$BACKUP_DIR/${PG_DB}_${TS}.sql.gz"

echo "Gerando backup compactado em $OUT_FILE..."
docker compose exec -T db pg_dump -U "$PG_USER" -d "$PG_DB" | gzip -9 > "$OUT_FILE"
chmod 600 "$OUT_FILE"

# Retém somente os 7 backups mais recentes
ls -1t "$BACKUP_DIR"/${PG_DB}_*.sql.gz 2>/dev/null | tail -n +8 | xargs -r rm -f

echo "Backup concluído: $(du -h "$OUT_FILE" | cut -f1)"
