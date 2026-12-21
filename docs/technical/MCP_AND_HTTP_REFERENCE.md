# Referência de Interfaces MCP, HTTP e Configuração (`.env`)

Este documento especifica todos os **12 endpoints HTTP** expostos pelo `BiblicalExegesisMcp.Server` (`v2.4.0`), o contrato do transporte MCP Streamable HTTP, códigos de erro e o catálogo completo de variáveis de ambiente.

---

## 1. Catálogo dos 12 Endpoints HTTP

| Método | Rota | Autenticação | Rate Limit | Descrição |
| :---: | :--- | :--- | :--- | :--- |
| `POST`/`GET` | `/mcp` | OAuth 2.1 JWT **ou** `MCP_API_KEY` *(aberto só se ambos desativados em dev)* | `mcp-fixed` (`RATE_LIMIT_PER_MINUTE`, padrão `60/min`) | Endpoint principal **MCP Streamable HTTP (`Stateless = true`)** que expõe as 13 Tools e os 5 Prompts. |
| `GET` | `/health/live` | Público (sempre) | Isento | Liveness probe para Docker/monitoramento (`{"status":"alive","database":true}` ou `503`). |
| `GET` | `/health` | Público *(ou protegido se `PROTECT_HEALTH=true`)* | Padrão | Saúde detalhada com contagens de todas as tabelas e auditoria `etl_metadata` das 20 fontes. |
| `GET` | `/.well-known/oauth-protected-resource` | Público | CORS liberado | Metadados RFC 9728 do recurso protegido MCP. |
| `GET` | `/.well-known/oauth-protected-resource/mcp` | Público | CORS liberado | Metadados RFC 9728 específicos para o caminho `/mcp` (usado pelo Gemini Web). |
| `GET` | `/.well-known/oauth-authorization-server` | Público | CORS liberado | Metadados RFC 8414 do Authorization Server (endpoints, PKCE `S256`, grant types). |
| `GET` | `/.well-known/openid-configuration` | Público | CORS liberado | Alias de compatibilidade dos metadados do servidor de autorização. |
| `POST` | `/oauth/register` | Público | `oauth-strict` (`10..20/min`) | Dynamic Client Registration (RFC 7591) para clientes MCP como Gemini Web. |
| `GET` | `/oauth/authorize` | Público | `oauth-strict` | Renderiza tela HTML de **Entrar / Criar Conta** com token CSRF HMAC embutido. |
| `POST` | `/oauth/authorize` | Credenciais de usuário + CSRF | `oauth-strict` | Autentica/cadastra usuário, valida convite (se `invite_only`) e redireciona com `code` PKCE. |
| `POST` | `/oauth/token` | PKCE `code_verifier` ou `refresh_token` | `oauth-strict` | Emite JWT Access Token (`1h`) + Refresh Token rotativo (`30d`) (`authorization_code` / `refresh_token`). |
| `POST` | `/oauth/revoke` | Refresh Token | `oauth-strict` | Revoga refresh token no banco (`revoked = TRUE`, RFC 7009). |

---

## 2. Contrato do Transporte MCP (`/mcp`)

- **Protocolo:** Model Context Protocol — Streamable HTTP (`ModelContextProtocol.AspNetCore`), configurado com `options.Stateless = true`.
- **Identificação do Servidor:** `Name = "biblical-exegesis-mcp"`, `Version = "2.4.0"`.
- **Primitivas Expostas:**
  - `tools/list` e `tools/call` → **13 ferramentas** (especificadas em [`FEATURES_DETAILED.md`](../product/FEATURES_DETAILED.md)).
  - `prompts/list` e `prompts/get` → **5 prompts exegéticos** (`exegese_pericope`, `estudo_palavra`, `aparato_critico`, `panorama_entidade`, `preparo_expositivo`).
- **Formato de Retorno:** Markdown estruturado UTF-8 (tabelas, cabeçalhos, citações em grego politônico/hebraico massorético e destaques em negrito), otimizado para leitura direta por LLMs sem desperdício excessivo de tokens.
- **Cabeçalhos de Autenticação Aceitos em `/mcp`:**
  1. `Authorization: Bearer <JWT_OAUTH_2_1>` (prioridade 1 quando `OAUTH_ENABLED=true` e o token contém `.`).
  2. `Authorization: Bearer <MCP_API_KEY>` (fallback estático para Antigravity / Gemini CLI / scripts).
  3. `X-API-Key: <MCP_API_KEY>` (alternativa em cabeçalho).
  4. `?api_key=<MCP_API_KEY>` (aceito **somente** se `ALLOW_QUERY_API_KEY=true`).
- **Nota de Proxy Reverso:** Em Nginx, o bloco `location /mcp` **deve** definir `proxy_buffering off;` e `proxy_http_version 1.1;` para não reter eventos Streamable HTTP.

---

## 3. Códigos de Status HTTP e Respostas de Erro

| Status | Quando Ocorre | Cabeçalhos / Payload |
| :---: | :--- | :--- |
| **`200 OK`** | Consulta MCP, descoberta OAuth, token ou health check bem-sucedido. | JSON ou Streamable HTTP (`application/json` / `text/event-stream`). |
| **`302 Found`** | Aprovação bem-sucedida em `POST /oauth/authorize`. | `Location: <redirect_uri>?code=<opaque>&state=<state>`. |
| **`400 Bad Request`** | Parâmetros OAuth inválidos, `code_verifier` PKCE incorreto, `redirect_uri` divergente ou CSRF expirado. | `{"error":"invalid_request"|"invalid_grant", "error_description":"..."}`. |
| **`401 Unauthorized`** | Token ausente, expirado, assinatura inválida ou usuário desativado (`is_active = false`). | `WWW-Authenticate: Bearer resource_metadata="<issuer>/.well-known/oauth-protected-resource/mcp", scope="mcp:read"` + JSON `{"error":"unauthorized", ...}`. |
| **`429 Too Many Requests`** | Limite por IP excedido em `mcp-fixed` ou `oauth-strict` (`QueueLimit = 0`, rejeição imediata). | `Retry-After: 60` + `{"error":"Too Many Requests: rate limit exceeded. Try again in 60 seconds."}`. |
| **`503 Service Unavailable`** | Banco PostgreSQL inacessível em `/health` ou `/health/live`. | `{"status":"unhealthy","database":false,"error":"..."}`. |

---

## 4. Catálogo Completo de Variáveis de Ambiente (`.env`)

Todas as variáveis definidas em [`.env.example`](../../.env.example):

| Variável | Obrigatória (Prod OCI) | Valor Padrão | Descrição e Impacto |
| :--- | :---: | :--- | :--- |
| `POSTGRES_USER` | Sim | `exegesis` | Usuário do PostgreSQL 17. |
| `POSTGRES_PASSWORD` | Sim | `change_me_strong_password` | Senha forte do PostgreSQL (nunca usar o padrão em produção). |
| `POSTGRES_DB` | Sim | `greek_nt` | Nome do banco PostgreSQL (mantido por compatibilidade de volumes). |
| `MCP_PORT` | Não | `8080` | Porta local do `mcp-server` no `docker-compose.yml`. |
| `MCP_DOMAIN` | Sim (Caddy) | `meu-exegesis.duckdns.org` | Domínio HTTPS usado pelo Caddy e como issuer canônico OAuth. |
| `MCP_API_KEY` | Sim (`oci.yml`) | *(vazio em dev)* | Chave Bearer estática (`openssl rand -hex 32`) e base padrão de derivação HMAC se `OAUTH_SIGNING_SECRET` não for definido. |
| `REQUIRE_API_KEY` | Auto (`oci.yml`) | `false` | Se `true`, impede o servidor de subir sem `MCP_API_KEY` ou `OAUTH_ENABLED=true`. |
| `RATE_LIMIT_PER_MINUTE` | Não | `60` | Limite de requisições por minuto por IP em `/mcp` (`0` desabilita). |
| `ALLOW_QUERY_API_KEY` | Não | `false` | Habilita `?api_key=...` apenas para clientes legados (mantenha `false` em produção). |
| `PROTECT_HEALTH` | Não | `false` | Se `true`, exige autenticação em `/health` (`/health/live` permanece sempre público). |
| `OAUTH_ENABLED` | Não | `true` | Ativa endpoints `/.well-known/*`, `/oauth/*` e validação JWT OAuth 2.1. |
| `OAUTH_REGISTRATION_MODE` | Não | `open` | Controla cadastro na tela OAuth: `open` (livre), `invite_only` (exige convite) ou `closed` (somente contas criadas pelo admin). |
| `OAUTH_ACCESS_TOKEN_MINUTES` | Não | `60` | Validade do JWT Access Token em minutos. |
| `OAUTH_REFRESH_TOKEN_DAYS` | Não | `30` | Validade do Refresh Token rotativo em dias. |
| `OAUTH_SIGNING_SECRET` | Recomendado | *(derivado de `MCP_API_KEY`)* | Segredo dedicado para assinatura HS256 de JWTs e CSRF HMAC. |
| `OAUTH_INVITE_CODE` | Não | *(vazio)* | Código de convite inicial criado automaticamente no startup (para `invite_only`). |
| `OAUTH_ADMIN_EMAIL` | Não | *(vazio)* | E-mail de conta administradora criada automaticamente no startup. |
| `OAUTH_ADMIN_PASSWORD` | Não | *(vazio)* | Senha inicial da conta administradora bootstrap. |
| `MCP_IMAGE_PREFIX` | Não | `ghcr.io/gbad8/biblical-exegesis-mcp` | Prefixo das imagens multi-arch no GitHub Container Registry. |
| `MCP_IMAGE_TAG` | Não | `latest` | Tag da imagem Docker (`latest` ou SHA/versão fixa). |
| `DUCKDNS_SUBDOMAIN` | Opcional | *(vazio)* | Subdomínio DuckDNS para atualização automática via cron (`setup-oci.sh`). |
| `DUCKDNS_TOKEN` | Opcional | *(vazio)* | Token da conta DuckDNS usado pelo cron de atualização de IP. |
