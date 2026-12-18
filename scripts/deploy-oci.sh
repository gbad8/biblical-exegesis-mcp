#!/usr/bin/env bash
set -euo pipefail

# Deploy / atualização em 1 comando na Oracle Cloud Always Free (OCI)
# Uso:
#   ./scripts/deploy-oci.sh --run-etl           # Primeiro deploy (puxa GHCR, sobe DB, roda ETL e sobe Server+Caddy)
#   ./scripts/deploy-oci.sh                     # Atualização rápida (git pull + pull GHCR + restart sem recarregar DB)
#   ./scripts/deploy-oci.sh --build --run-etl   # Fallback compilando imagens localmente na VM

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_DIR"

MODE="pull"
RUN_ETL="false"
SKIP_GIT="false"

for arg in "$@"; do
    case "$arg" in
        --pull) MODE="pull" ;;
        --build) MODE="build" ;;
        --run-etl) RUN_ETL="true" ;;
        --skip-git) SKIP_GIT="true" ;;
        *) echo "Flag desconhecida: $arg"; exit 1 ;;
    esac
done

if [ ! -f .env ]; then
    echo "ERRO: .env não encontrado. Execute ./scripts/setup-oci.sh primeiro."
    exit 1
fi

set -a
# shellcheck disable=SC1091
source .env
set +a

if [ -z "${MCP_DOMAIN:-}" ] || [ "$MCP_DOMAIN" = "meu-exegesis.duckdns.org" ] || [ "$MCP_DOMAIN" = "mcp.example.com" ]; then
    echo "AVISO: MCP_DOMAIN está com valor padrão ('${MCP_DOMAIN:-vazio}'). Edite .env antes de expor HTTPS público."
fi

COMPOSE=(docker compose -f docker-compose.yml -f docker-compose.oci.yml)

if [ "$SKIP_GIT" = "false" ] && [ -d .git ]; then
    echo "[1/5] Atualizando repositório (git pull)..."
    git pull --ff-only
else
    echo "[1/5] Pulando git pull."
fi

if [ "$MODE" = "pull" ]; then
    echo "[2/5] Baixando imagens pré-compiladas do GHCR..."
    "${COMPOSE[@]}" pull mcp-server caddy db
    if [ "$RUN_ETL" = "true" ]; then
        "${COMPOSE[@]}" --profile etl pull etl
    fi
else
    echo "[2/5] Compilando imagens localmente na VM..."
    "${COMPOSE[@]}" build mcp-server
    if [ "$RUN_ETL" = "true" ]; then
        "${COMPOSE[@]}" --profile etl build etl
    fi
fi

echo "[3/5] Garantindo PostgreSQL 17 ativo e saudável..."
"${COMPOSE[@]}" up -d db

if [ "$RUN_ETL" = "true" ]; then
    echo "[4/5] Executando pipeline ETL completo (20 datasets AT + LXX + NT)..."
    "${COMPOSE[@]}" --profile etl run --rm etl
else
    echo "[4/5] Pulando ETL (use --run-etl para recarregar o banco)."
fi

echo "[5/5] Subindo mcp-server + Caddy (HTTPS automático)..."
"${COMPOSE[@]}" up -d --remove-orphans mcp-server caddy

echo ""
echo "Aguardando servidor responder..."
sleep 4
if [ -n "${MCP_DOMAIN:-}" ] && [ "$MCP_DOMAIN" != "localhost" ]; then
    curl -fsS "https://${MCP_DOMAIN}/health" | head -c 500 || echo "(HTTPS ainda emitindo certificado Let's Encrypt — teste novamente em 15s: curl https://${MCP_DOMAIN}/health)"
fi
echo ""
echo "=== Deploy OCI concluído! ==="
