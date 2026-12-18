# Guia de Deploy — Oracle Cloud Always Free (OCI) + DuckDNS

Este guia coloca o **Biblical Exegesis MCP Server** (13 tools + 5 prompts, 20 datasets abertos) no ar 24/7 com **URL HTTPS fixa e gratuita** na VM **Always Free da Oracle Cloud (`VM.Standard.E2.1.Micro` 1 GB RAM ou `Ampere A1`)**.

> **Consumo real medido:** ~`196 MiB` de RAM total (`db` 125 MiB + `mcp-server` 53 MiB + `caddy` 18 MiB) e `380 MB` de disco — roda com folga na VM gratuita de 1 GB RAM.

---

## 1. Criar a VM e Liberar Portas na Oracle Cloud (OCI)

1. No painel da OCI, crie uma instância **Compute → Instances**:
   - **Image:** Ubuntu 22.04 ou 24.04 Minimal/Standard.
   - **Shape:** `VM.Standard.E2.1.Micro` (Always Free, 1 GB RAM, `amd64`) ou `VM.Standard.A1.Flex` (Always Free, `arm64`).
   - Baixe a chave SSH privada e anote o **IP Público** da VM. *(Dica: em Networking → Reserved Public IPs, reserve um IP fixo gratuito para nunca mudar.)*
2. Abra as portas **80** e **443** na rede da OCI:
   - Na página da instância → clique na **Subnet** → **Default Security List** → **Add Ingress Rules**:
     - Regra 1: Source CIDR `0.0.0.0/0`, Protocol `TCP`, Destination Port Range `80`.
     - Regra 2: Source CIDR `0.0.0.0/0`, Protocol `TCP`, Destination Port Range `443`.

---

## 2. Criar Subdomínio Gratuito no DuckDNS

1. Acesse [https://www.duckdns.org](https://www.duckdns.org) e faça login (GitHub ou Google).
2. Crie um subdomínio (ex.: `meu-exegesis` → `meu-exegesis.duckdns.org`).
3. Cole o **IP Público** da sua VM da Oracle no campo `current ip` e clique em **update ip**.
4. Copie o seu **token** do topo da página do DuckDNS (opcional, para renovação automática de IP).

---

## 3. Provisionar a VM e Subir o Servidor

Conecte via SSH na VM:
```bash
ssh ubuntu@SEU_IP_PUBLICO
```

Clone o repositório e rode o setup inicial (cria swap de 2 GB, instala Docker, abre firewall local e gera `.env` com `MCP_API_KEY`):
```bash
git clone https://github.com/gbad8/biblical-exegesis-mcp.git
cd biblical-exegesis-mcp
chmod +x scripts/*.sh
./scripts/setup-oci.sh
```

> Se o Docker foi instalado agora, recarregue seu grupo de usuário com `newgrp docker` (ou reconecte via SSH).

Edite o `.env` gerado para definir seu domínio DuckDNS (e, se quiser, o token do DuckDNS e/ou `ALLOW_QUERY_API_KEY=true` caso o cliente web não aceite cabeçalhos `Authorization`):
```bash
nano .env
```
Ajuste no mínimo:
```dotenv
MCP_DOMAIN=meu-exegesis.duckdns.org
DUCKDNS_SUBDOMAIN=meu-exegesis
DUCKDNS_TOKEN=seu-token-duckdns
```
*(Se preencheu `DUCKDNS_SUBDOMAIN` e `DUCKDNS_TOKEN`, rode `./scripts/setup-oci.sh` novamente para ativar o cron de 5 em 5 minutos.)*

### Subir pela primeira vez (com carga completa dos 20 datasets):
```bash
# Modo rápido (~15s de download de imagens prontas no GHCR + ~80s de ETL):
./scripts/deploy-oci.sh --run-etl

# Ou, se preferir compilar localmente na VM (sem usar GHCR):
./scripts/deploy-oci.sh --build --run-etl
```

Verifique se o HTTPS Let's Encrypt e os 20 datasets subiram:
```bash
curl https://meu-exegesis.duckdns.org/health
```

---

## 4. Conectar nos Clientes de IA

Copie a chave `MCP_API_KEY` do seu `.env` (`grep ^MCP_API_KEY .env`):

### Antigravity (`~/.gemini/config/mcp_config.json`)
```json
{
  "mcpServers": {
    "biblical-exegesis": {
      "url": "https://meu-exegesis.duckdns.org/mcp",
      "headers": {
        "Authorization": "Bearer SUA_MCP_API_KEY"
      }
    }
  }
}
```

### Gemini CLI
```json
{
  "mcpServers": {
    "biblical-exegesis": {
      "httpUrl": "https://meu-exegesis.duckdns.org/mcp",
      "headers": {
        "Authorization": "Bearer SUA_MCP_API_KEY"
      }
    }
  }
}
```

### Gemini Web
- **URL do servidor MCP:** `https://meu-exegesis.duckdns.org/mcp`
- **Cabeçalho (se o conector permitir):** `Authorization: Bearer SUA_MCP_API_KEY`
- **Se o conector web aceitar apenas a URL (sem cabeçalho):** defina `ALLOW_QUERY_API_KEY=true` no `.env`, rode `./scripts/deploy-oci.sh --skip-git`, e use:
  `https://meu-exegesis.duckdns.org/mcp?api_key=SUA_MCP_API_KEY`
  *(O Caddy remove automaticamente o `api_key` dos logs de acesso.)*

---

## 5. Manutenção do Dia a Dia

- **Atualizar o servidor após um `git push`:**
  ```bash
  ./scripts/deploy-oci.sh
  ```
- **Recarregar datasets após mudança no ETL:**
  ```bash
  ./scripts/deploy-oci.sh --run-etl
  ```
- **Fazer backup compactado do banco:**
  ```bash
  ./scripts/backup-db.sh
  ```
- **Ver logs em tempo real:**
  ```bash
  docker compose -f docker-compose.yml -f docker-compose.oci.yml logs -f mcp-server caddy
  ```
