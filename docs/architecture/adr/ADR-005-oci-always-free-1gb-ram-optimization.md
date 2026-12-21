# ADR-005 — Otimização para Oracle Cloud Always Free (VM `E2.1.Micro` 1 GB RAM)

- **Status:** Aceita
- **Data:** 2026-12-18

## Contexto

O objetivo de hospedagem é manter o servidor no ar **24/7 a custo zero** na camada **Always Free da Oracle Cloud (`VM.Standard.E2.1.Micro`, 1 GB RAM, 1/8 OCPU)** — ou em `Ampere A1` (`arm64`) — convivendo inclusive com outros serviços pré-existentes na VM (como Nginx na porta 80/443). Na primeira execução real na VM de 1/8 OCPU, o ETL excedeu o timeout padrão de 30s do Npgsql durante `NpgsqlBinaryImporter.Complete`, e o Caddy disputou a porta 80 com o Nginx do host.

## Decisão

1. **Imagens multi-arch pré-compiladas no GHCR** (`linux/amd64` e `linux/arm64` via GitHub Actions) para evitar compilar o SDK .NET dentro da VM de 1 GB RAM.
2. **Automação de provisionamento (`scripts/setup-oci.sh`)** criando **2 GB de swap**, firewall local e cron DuckDNS opcional.
3. **Tuning do ETL para CPU compartilhada:** `CommandTimeout = 600s`, `KeepAlive = 30s`, `SET LOCAL synchronous_commit = off` e `ANALYZE` final.
4. **Suporte a duas topologias de proxy reverso:**
   - VM dedicada: `docker-compose.oci.yml` com **Caddy 2** (`~18 MiB` RAM) + Let's Encrypt automático.
   - VM com Nginx existente: override `docker-compose.nginx.yml` expondo apenas `127.0.0.1:8080` atrás do Nginx do host com Certbot.
5. **Rate Limiting nativo (.NET 10) com `QueueLimit = 0`:** rejeita excessos instantaneamente com `HTTP 429` sem segurar sockets/memória esperando em fila.

## Alternativas Consideradas

- **Render.com (Free Tier):** hiberna após inatividade (cold start de 30–60s que derruba sessões MCP) e expira PostgreSQL gratuito periodicamente.
- **Cloudflare Quick Tunnel local:** muda de URL a cada reinício do PC do usuário e exige máquina pessoal ligada 24/7.

## Consequências

- **Positivas:** operação contínua 24/7 com URL HTTPS fixa (`https://mcp-exegesis.duckdns.org/mcp`), consumindo apenas **`~178–196 MiB` de RAM** e **`380 MB` de disco**; ETL completo concluindo de forma confiável em `~339s`.
- **Negativas / Trade-offs:** capacidade vertical limitada a ~1 GB RAM (suficiente para dezenas de usuários acadêmicos simultâneos; escalável migrando para `Ampere A1` sem mudar código graças às imagens `arm64`).
