# Runbook Operacional e Troubleshooting (Produção OCI)

Guia prático para operação diária, manutenção, gestão de usuários, backup/restore e diagnóstico de incidentes do **Biblical Exegesis MCP Server** na **Oracle Cloud Always Free (`VM.Standard.E2.1.Micro` 1 GB RAM)**.

Para o passo a passo de provisionamento inicial da VM do zero, consulte [`docs/DEPLOY_OCI.md`](../DEPLOY_OCI.md).

---

## 1. Topologias de Produção Suportadas

| Topologia | Quando Usar | Comando de Subida |
| :--- | :--- | :--- |
| **A. Caddy 2 em Container** *(VM dedicada)* | Portas `80` e `443` livres na VM. HTTPS Let's Encrypt automático via [`Caddyfile`](../../Caddyfile). | `docker compose -f docker-compose.yml -f docker-compose.oci.yml up -d` |
| **B. Nginx no Host + Certbot** *(VM compartilhada com outros sites)* | A VM já hospeda outros projetos no Nginx na porta `80`/`443` (cenário real de produção com `gdls.app`). | `docker compose -f docker-compose.yml -f docker-compose.oci.yml -f docker-compose.nginx.yml up -d db mcp-server` |

> Na Topologia B, o override [`docker-compose.nginx.yml`](../../docker-compose.nginx.yml) expõe `127.0.0.1:8080:8080` exclusivamente para o loopback local, e o Nginx do host faz proxy HTTPS para `/health`, `/.well-known/`, `/oauth/` e `/mcp` (com `proxy_buffering off;` em `/mcp`).

---

## 2. Procedimentos Operacionais Padrão (SOPs)

### 2.1 Gestão de Usuários, Convites e Auditoria ([`scripts/users-oci.sh`](../../scripts/users-oci.sh))
```bash
# Listar contas cadastradas e último acesso
sudo ./scripts/users-oci.sh list

# Ranking de uso por usuário (24h / 7 dias / total)
sudo ./scripts/users-oci.sh stats

# Últimas N chamadas MCP registradas (método + ferramenta + status HTTP)
sudo ./scripts/users-oci.sh recent 30

# Bloquear conta e revogar todos os refresh tokens (efeito em <= 60s para JWTs ativos)
sudo ./scripts/users-oci.sh disable usuario@exemplo.com

# Reativar conta bloqueada
sudo ./scripts/users-oci.sh enable usuario@exemplo.com

# Criar/atualizar código de convite (usado quando OAUTH_REGISTRATION_MODE=invite_only)
sudo ./scripts/users-oci.sh invite-create TURMA2026 30 "Seminário Teológico"

# Listar convites e contagem de usos
sudo ./scripts/users-oci.sh invites
```

### 2.2 Atualização de Versão (`deploy-oci.sh`)
- **Atualização rotineira de código (sem re-ETL — ~15 segundos, preserva usuários e corpus):**
  ```bash
  git pull origin main
  ./scripts/deploy-oci.sh
  ```
- **Atualização com recarga completa dos 20 datasets (~6 min na `E2.1.Micro`, preserva contas `oauth_*`):**
  ```bash
  ./scripts/deploy-oci.sh --run-etl
  ```
- **Na Topologia B (Nginx no host):**
  ```bash
  git pull origin main
  sudo docker compose -f docker-compose.yml -f docker-compose.oci.yml -f docker-compose.nginx.yml pull mcp-server
  sudo docker compose -f docker-compose.yml -f docker-compose.oci.yml -f docker-compose.nginx.yml up -d --no-deps mcp-server
  ```

### 2.3 Backup e Procedimento de Restore ([`scripts/backup-db.sh`](../../scripts/backup-db.sh))
- **Gerar backup compactado** (mantém automaticamente os 7 mais recentes em `./backups/` com permissão `600`):
  ```bash
  ./scripts/backup-db.sh
  ```
- **Restore completo em caso de falha:**
  ```bash
  # 1. Parar o servidor MCP para evitar escritas concorrentes
  docker compose stop mcp-server

  # 2. Restaurar o dump desejado sobre o banco PostgreSQL
  gunzip -c backups/greek_nt_AAAAMMDD_HHMMSS.sql.gz \
    | docker compose exec -T db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"

  # 3. Subir o servidor MCP e validar /health
  docker compose start mcp-server
  curl -s http://127.0.0.1:8080/health | head -c 300
  ```

### 2.4 Rotação de Credenciais
- **Rotacionar `MCP_API_KEY`:** atualize no `.env`, reinicie `mcp-server` (`up -d --no-deps mcp-server`) e atualize `mcp_config.json` no Antigravity/Gemini CLI. *(Atenção: se `OAUTH_SIGNING_SECRET` não estiver definido separadamente, alterar `MCP_API_KEY` invalida JWTs OAuth ativos e força refresh automático nos clientes.)*
- **Rotacionar `OAUTH_SIGNING_SECRET`:** defina explicitamente no `.env` com `openssl rand -hex 32` para desacoplar a assinatura JWT da `MCP_API_KEY`.

### 2.5 Monitoramento Rápido de Saúde e Recursos
```bash
# Consumo de RAM e CPU dos containers (esperado: db ~125 MiB, mcp-server ~53 MiB)
docker stats --no-stream

# Logs em tempo real do servidor MCP
docker compose logs -f --tail=100 mcp-server

# Saúde e contagens dos 20 datasets
curl -s https://<seu-dominio>/health
```

---

## 3. Guia de Troubleshooting (Incidentes Reais Documentados)

### Incidente 1 — Caddy falha ao subir: `failed to bind host port 0.0.0.0:80: address already in use`
- **Causa:** A VM já possui **Nginx** (ou Apache) rodando diretamente no host nas portas `80`/`443` para outro site.
- **Diagnóstico:** `sudo ss -tlnp | grep -E ':80 |:443'`
- **Solução:** Não suba o serviço `caddy`. Use a **Topologia B (`docker-compose.nginx.yml`)** para rodar apenas `db` + `mcp-server` em `127.0.0.1:8080` e configure um *server block* no Nginx do host + `certbot --nginx -d seu-dominio.duckdns.org`.

### Incidente 2 — Domínio HTTPS responde *"Welcome to nginx!"* ou `404 Not Found` em `/health`
- **Causa:** O arquivo `/etc/nginx/sites-available/biblical-exegesis-mcp` manteve o placeholder `SEU_SUBDOMINIO.duckdns.org`, fazendo o Certbot anexar o bloco HTTPS `443` ao arquivo `/etc/nginx/sites-enabled/default`.
- **Diagnóstico:** `sudo nginx -T 2>/dev/null | grep -E "# configuration file|listen|server_name|proxy_pass"`
- **Solução:**
  1. Corrija `server_name` no site `biblical-exegesis-mcp` para o domínio real.
  2. Remova `/etc/nginx/sites-enabled/default` se não for usado.
  3. Reinstale o certificado no bloco correto: `sudo certbot install --nginx --cert-name seu-dominio.duckdns.org` e execute `sudo nginx -t && sudo systemctl reload nginx`.

### Incidente 3 — ETL aborta com `System.TimeoutException: Timeout during reading attempt` em `NpgsqlBinaryImporter.Complete`
- **Causa:** Em VMs de `1/8 OCPU` (`E2.1.Micro`), o flush final de `306.943` linhas no PostgreSQL podia ultrapassar o timeout padrão de `30s` do Npgsql.
- **Solução:** Já corrigido a partir da `v2.3.0` (`CommandTimeout=600`, `KeepAlive=30`, `SET LOCAL synchronous_commit=off`). Certifique-se de rodar uma imagem atualizada (`>= v2.3.0`) e de ter os **2 GB de swap** criados pelo `scripts/setup-oci.sh`.

### Incidente 4 — Gemini Web exibe *"Este servidor MCP usa um método de autenticação que o Gemini não aceita"*
- **Causa:** O servidor estava apenas com `MCP_API_KEY` estático (`OAUTH_ENABLED=false`) ou o Nginx não encaminhava `/.well-known/` e `/oauth/`.
- **Solução:** Confirme `OAUTH_ENABLED=true` no `.env`, verifique os blocos `location /.well-known/` e `location /oauth/` no Nginx e teste:
  ```bash
  curl -i -X POST https://<seu-dominio>/mcp
  # Deve retornar 401 com WWW-Authenticate: Bearer resource_metadata="..."
  ```

### Incidente 5 — `docker compose pull` falha com `required variable MCP_API_KEY is missing a value`
- **Causa:** O `docker-compose.oci.yml` exige `MCP_API_KEY` preenchida no `.env` por segurança.
- **Solução:** Gere uma chave forte com `openssl rand -hex 32` e preencha `MCP_API_KEY=...` no `.env` antes de rodar `docker compose`.

### Incidente 6 — Gemini Web mostra o prefixo `[Personalizado]` antes do nome do MCP
- **Causa:** Comportamento nativo e obrigatório da interface do Google Gemini para qualquer servidor MCP remoto adicionado manualmente pelo usuário. Não é erro do servidor nem pode ser removido pelo backend.
