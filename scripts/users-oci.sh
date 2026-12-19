#!/usr/bin/env bash
set -euo pipefail

# Gestão de usuários OAuth 2.1, convites e auditoria de uso na OCI (via PostgreSQL container)
# Uso:
#   ./scripts/users-oci.sh list
#   ./scripts/users-oci.sh stats
#   ./scripts/users-oci.sh recent [limit]
#   ./scripts/users-oci.sh disable <email>
#   ./scripts/users-oci.sh enable <email>
#   ./scripts/users-oci.sh invite-create <codigo> [max_uses] [label]
#   ./scripts/users-oci.sh invites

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
CMD="${1:-help}"

run_sql() {
    docker compose exec -T db psql -U "$PG_USER" -d "$PG_DB" -v ON_ERROR_STOP=1 "$@"
}

case "$CMD" in
    list)
        run_sql -c "SELECT email, display_name, role, is_active, invite_code_used AS invite, created_at::timestamp(0) AS created, last_seen_at::timestamp(0) AS last_seen FROM oauth_users ORDER BY created_at DESC;"
        ;;
    stats)
        run_sql -c "SELECT COALESCE(u.email, l.actor_label) AS usuario, COALESCE(u.display_name, '-') AS nome, COALESCE(u.is_active::text, '-') AS ativo, COUNT(*) AS total_calls, COUNT(*) FILTER (WHERE l.created_at > NOW() - INTERVAL '24 hours') AS calls_24h, COUNT(*) FILTER (WHERE l.created_at > NOW() - INTERVAL '7 days') AS calls_7d, MAX(l.created_at)::timestamp(0) AS ultimo_uso FROM oauth_usage_logs l LEFT JOIN oauth_users u ON u.user_id = l.user_id GROUP BY 1, 2, 3 ORDER BY total_calls DESC;"
        ;;
    recent)
        LIMIT="${2:-25}"
        run_sql -c "SELECT created_at::timestamp(0) AS quando, actor_label AS usuario, mcp_method, status_code FROM oauth_usage_logs ORDER BY id DESC LIMIT ${LIMIT};"
        ;;
    disable)
        EMAIL="${2:?Uso: $0 disable <email>}"
        run_sql -v email="$EMAIL" <<'SQL'
UPDATE oauth_users SET is_active = FALSE WHERE lower(email) = lower(:'email');
UPDATE oauth_refresh_tokens SET revoked = TRUE WHERE user_id IN (SELECT user_id FROM oauth_users WHERE lower(email) = lower(:'email'));
SELECT email, is_active FROM oauth_users WHERE lower(email) = lower(:'email');
SQL
        echo "Usuário '$EMAIL' desativado e refresh tokens revogados."
        ;;
    enable)
        EMAIL="${2:?Uso: $0 enable <email>}"
        run_sql -v email="$EMAIL" -c "UPDATE oauth_users SET is_active = TRUE WHERE lower(email) = lower(:'email'); SELECT email, is_active FROM oauth_users WHERE lower(email) = lower(:'email');"
        ;;
    invite-create)
        CODE="${2:?Uso: $0 invite-create <codigo> [max_uses] [label]}"
        MAX_USES="${3:-10}"
        LABEL="${4:-Convite manual}"
        run_sql -v code="$CODE" -v max_uses="$MAX_USES" -v label="$LABEL" -c "INSERT INTO oauth_invites (code, label, max_uses, is_active) VALUES (:'code', :'label', :max_uses, TRUE) ON CONFLICT (code) DO UPDATE SET max_uses = EXCLUDED.max_uses, label = EXCLUDED.label, is_active = TRUE; SELECT code, label, uses_count, max_uses, is_active FROM oauth_invites WHERE code = :'code';"
        ;;
    invites)
        run_sql -c "SELECT code, label, uses_count, max_uses, is_active, expires_at::timestamp(0) AS expires FROM oauth_invites ORDER BY created_at DESC;"
        ;;
    *)
        echo "Uso: $0 {list|stats|recent [N]|disable <email>|enable <email>|invite-create <codigo> [max_uses] [label]|invites}"
        exit 1
        ;;
esac
