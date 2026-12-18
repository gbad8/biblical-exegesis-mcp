#!/usr/bin/env bash
set -euo pipefail

# Provisionamento idempotente para Oracle Cloud Always Free (E2.1.Micro 1 GB RAM ou Ampere A1)
# Uso: ./scripts/setup-oci.sh

REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$REPO_DIR"

echo "=== Biblical Exegesis MCP — Setup Oracle Cloud (OCI) ==="

# 1. Criar swapfile de 2 GB se não existir (essencial em VM de 1 GB RAM)
if ! swapon --show | grep -q '/swapfile'; then
    if [ ! -f /swapfile ]; then
        echo "[1/5] Criando swapfile de 2 GB em /swapfile..."
        sudo fallocate -l 2G /swapfile || sudo dd if=/dev/zero of=/swapfile bs=1M count=2048
        sudo chmod 600 /swapfile
        sudo mkswap /swapfile
    fi
    sudo swapon /swapfile
    if ! grep -q '^/swapfile ' /etc/fstab; then
        echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab >/dev/null
    fi
    echo 'vm.swappiness=10' | sudo tee /etc/sysctl.d/99-exegesis-swap.conf >/dev/null
    sudo sysctl -p /etc/sysctl.d/99-exegesis-swap.conf >/dev/null || true
    echo "      -> Swap de 2 GB ativo."
else
    echo "[1/5] Swap já configurado."
fi

# 2. Instalar Docker Engine + Docker Compose plugin se necessário
if ! command -v docker >/dev/null 2>&1; then
    echo "[2/5] Instalando Docker Engine e Compose plugin..."
    curl -fsSL https://get.docker.com | sudo sh
    sudo usermod -aG docker "$USER"
    echo "      -> Docker instalado. (Você pode precisar relogar ou rodar 'newgrp docker'.)"
else
    echo "[2/5] Docker já instalado: $(docker --version)"
fi

# 3. Abrir portas 80/tcp e 443/tcp no firewall local da VM (Ubuntu OCI usa iptables por padrão)
echo "[3/5] Garantindo portas 80/tcp e 443/tcp abertas no firewall local..."
if command -v ufw >/dev/null 2>&1 && sudo ufw status | grep -q "Status: active"; then
    sudo ufw allow 80/tcp
    sudo ufw allow 443/tcp
elif command -v iptables >/dev/null 2>&1; then
    sudo iptables -C INPUT -p tcp --dport 80 -j ACCEPT 2>/dev/null || sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 80 -j ACCEPT
    sudo iptables -C INPUT -p tcp --dport 443 -j ACCEPT 2>/dev/null || sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 443 -j ACCEPT
    if command -v netfilter-persistent >/dev/null 2>&1; then
        sudo netfilter-persistent save >/dev/null
    fi
fi
echo "      -> Lembre-se de também liberar TCP 80 e 443 na VCN Security List no console da OCI!"

# 4. Criar .env com senhas seguras se ainda não existir
if [ ! -f .env ]; then
    echo "[4/5] Gerando .env inicial com senhas criptográficas..."
    cp .env.example .env
    PG_PASS="$(openssl rand -hex 24)"
    API_KEY="$(openssl rand -hex 32)"
    sed -i "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=${PG_PASS}|" .env
    sed -i "s|^MCP_API_KEY=.*|MCP_API_KEY=${API_KEY}|" .env
    chmod 600 .env
    echo "      -> .env criado com chmod 600."
    echo "      -> EDITE .env e defina MCP_DOMAIN (ex.: seu-subdominio.duckdns.org)!"
    echo "      -> Sua MCP_API_KEY gerada está salva em .env."
else
    chmod 600 .env
    echo "[4/5] .env já existe (permissões garantidas em 600)."
fi

# 5. Configurar cron do DuckDNS se DUCKDNS_SUBDOMAIN e DUCKDNS_TOKEN estiverem preenchidos no .env
set -a
# shellcheck disable=SC1091
source .env
set +a

if [ -n "${DUCKDNS_SUBDOMAIN:-}" ] && [ -n "${DUCKDNS_TOKEN:-}" ]; then
    echo "[5/5] Configurando atualização automática do DuckDNS (${DUCKDNS_SUBDOMAIN}.duckdns.org)..."
    mkdir -p "$HOME/duckdns"
    cat > "$HOME/duckdns/duck.sh" <<EOF
#!/usr/bin/env bash
curl -fsS "https://www.duckdns.org/update?domains=${DUCKDNS_SUBDOMAIN}&token=${DUCKDNS_TOKEN}&ip=" >/dev/null
EOF
    chmod 700 "$HOME/duckdns/duck.sh"
    "$HOME/duckdns/duck.sh" && echo "      -> IP atualizado no DuckDNS com sucesso!"
    (crontab -l 2>/dev/null | grep -v 'duckdns/duck.sh'; echo "*/5 * * * * $HOME/duckdns/duck.sh >/dev/null 2>&1") | crontab -
else
    echo "[5/5] DuckDNS cron pulado (preencha DUCKDNS_SUBDOMAIN e DUCKDNS_TOKEN no .env e rode novamente se desejar)."
fi

echo ""
echo "=== Setup concluído! Próximo passo: ==="
echo "1. Verifique MCP_DOMAIN no arquivo .env"
echo "2. Execute: ./scripts/deploy-oci.sh --run-etl"
