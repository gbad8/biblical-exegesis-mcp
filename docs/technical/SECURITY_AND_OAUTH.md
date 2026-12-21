# Arquitetura de Segurança e Provedor OAuth 2.1 + PKCE

Este documento detalha o modelo de autenticação híbrida, a implementação OAuth 2.1 + PKCE compatível com o **Gemini Web**, as primitivas criptográficas utilizadas, os controles contra abuso e a análise de ameaças (STRIDE) do **Biblical Exegesis MCP Server (`v2.4.0`)**.

---

## 1. Modelo de Autenticação Híbrida (`ApiKeyAuthMiddleware`)

O middleware [`ApiKeyAuthMiddleware.cs`](../../src/BiblicalExegesisMcp.Server/Middleware/ApiKeyAuthMiddleware.cs) decide o controle de acesso na seguinte ordem estrita:

1. **Rotas sempre públicas:** `/health/live`, `/.well-known/*` e `/oauth/*` (e `/health` quando `PROTECT_HEALTH=false`).
2. **Modo desenvolvimento local aberto:** se `OAUTH_ENABLED=false` **e** `MCP_API_KEY` estiver vazio (com `REQUIRE_API_KEY=false`), libera acesso sem token.
3. **Prioridade 1 — JWT OAuth 2.1:** se `OAUTH_ENABLED=true` e o Bearer token contém `.` (formato JWT), valida assinatura `HS256`, `iss`, `aud`, expiração e verifica se `oauth_users.is_active = TRUE` (via cache de `60s`). Identifica o ator como o e-mail do usuário e popula `HttpContext.Items["AuthUserId"]`.
4. **Prioridade 2 — Fallback `MCP_API_KEY`:** compara o token com `MCP_API_KEY` usando `OAuthCrypto.FixedTimeEquals` (tempo constante). Identifica o ator como `api_key_admin` (ideal para Antigravity, Gemini CLI e scripts).
5. **Rejeição `401 Unauthorized`:** se `OAUTH_ENABLED=true`, inclui o cabeçalho RFC 9728 obrigatório para descoberta automática no Gemini Web:
   ```http
   WWW-Authenticate: Bearer resource_metadata="https://<dominio>/.well-known/oauth-protected-resource/mcp", scope="mcp:read"
   ```

---

## 2. Conformidade OAuth 2.1 + PKCE (`Server/Auth/`)

A implementação em [`OAuthEndpoints.cs`](../../src/BiblicalExegesisMcp.Server/Auth/OAuthEndpoints.cs) segue integralmente os padrões exigidos pela especificação MCP remota e pelo Gemini Web:

| Padrão / RFC | Implementação no Servidor |
| :--- | :--- |
| **RFC 9728 (OAuth Protected Resource Metadata)** | `/.well-known/oauth-protected-resource` e `/.well-known/oauth-protected-resource/mcp` declaram `resource`, `authorization_servers` e `scopes_supported: ["mcp:read"]`. |
| **RFC 8414 (Authorization Server Metadata)** | `/.well-known/oauth-authorization-server` anuncia `authorization_endpoint`, `token_endpoint`, `registration_endpoint`, `revocation_endpoint`, `code_challenge_methods_supported: ["S256"]` e `grant_types_supported: ["authorization_code", "refresh_token"]`. |
| **RFC 7591 (Dynamic Client Registration)** | `POST /oauth/register` valida `redirect_uris`, cria `client_id` único e persiste em `oauth_clients` (`token_endpoint_auth_method = "none"`, cliente público PKCE). |
| **OAuth 2.1 + PKCE (`S256` obrigatório)** | Rejeita qualquer tentativa sem `code_challenge_method=S256`; exige `code_verifier` de `43..128` caracteres e valida `Base64Url(SHA256(ASCII(code_verifier))) == code_challenge` em tempo constante. |
| **Rotação de Refresh Token** | Cada uso de `grant_type=refresh_token` revoga o token anterior e emite um novo par `(access_token, refresh_token)`. |

---

## 3. Primitivas Criptográficas (`OAuthCrypto.cs`)

Todas as operações utilizam exclusivamente `System.Security.Cryptography` nativo do `.NET 10` (sem dependências externas de criptografia):

| Função | Algoritmo / Parâmetros | Proteção Garantida |
| :--- | :--- | :--- |
| **Hash de Senha** | `PBKDF2-SHA256`, **`100.000` iterações**, salt aleatório `16 bytes`, hash `32 bytes` (`pbkdf2_sha256$100000$<salt>$<hash>`). | Resistente a rainbow tables e força bruta offline mesmo em eventual vazamento de backup. |
| **Comparação de Segredos** | `CryptographicOperations.FixedTimeEquals` em senhas, PKCE, CSRF, JWT e `MCP_API_KEY`. | Mitiga ataques de canal lateral (*timing attacks*). |
| **Access Token** | JWT `HS256` (`HMAC-SHA256`), validade padrão `60 min`, claims `sub`, `email`, `name`, `role`, `client_id`, `scope`, `iss`, `aud`, `iat`, `exp`. | Verificação stateless rápida sem query ao banco a cada requisição (exceto refresh de 60s do `is_active`). |
| **Códigos e Refresh Tokens** | `32 bytes` aleatórios (`RandomNumberGenerator`), armazenados no banco exclusivamente como **hash `SHA-256` hexadecimal**. | Mesmo com leitura direta do banco, tokens ativos não podem ser reutilizados. |
| **CSRF Stateless** | Token `<exp>.<HMAC-SHA256(signingKey, "csrf:" + exp|client_id|redirect_uri|code_challenge)>` (validade `20 min`). | Protege `POST /oauth/authorize` contra CSRF sem depender de cookies de terceiros frequentemente bloqueados em webviews/popups OAuth. |

---

## 4. Revogação, Rate Limiting e Auditoria

- **Revogação quase imediata:** ao executar `./scripts/users-oci.sh disable email@exemplo.com`, o banco marca `oauth_users.is_active = FALSE` e `oauth_refresh_tokens.revoked = TRUE`. O refresh token é rejeitado imediatamente e o cache de `is_active` expira em no máximo **`60 segundos`**, bloqueando até JWTs ainda dentro do prazo de 1h.
- **Rate Limiting por IP (`Program.cs`):**
  - Respeita `X-Forwarded-For` / `X-Forwarded-Proto` via `UseForwardedHeaders()` atrás de Nginx ou Caddy.
  - Política **`mcp-fixed`:** `RATE_LIMIT_PER_MINUTE` (padrão `60 req/min` por IP), `QueueLimit = 0` (`HTTP 429` imediato com `Retry-After: 60`).
  - Política **`oauth-strict`:** `10..20 req/min` por IP nos endpoints `/oauth/*` (mitiga brute-force de login/cadastro e abuso de DCR).
- **Auditoria Assíncrona (`oauth_usage_logs`):**
  - Em requisições `POST /mcp` de até `32 KB`, `TryPeekMcpMethodAsync` inspeciona de forma não destrutiva o campo JSON-RPC `method` + `params.name` (ex.: `tools/call:parse_verse`) e grava via `Task.Run` em background. Falhas na gravação de log nunca derrubam o tráfego MCP.

---

## 5. Resumo da Análise de Ameaças (STRIDE)

| Categoria | Ameaça | Controle Implementado |
| :--- | :--- | :--- |
| **Spoofing** | Roubo ou falsificação de token JWT / interceptação de `authorization_code`. | Assinatura `HS256` com segredo forte + PKCE `S256` obrigatório + `redirect_uri` exato + HTTPS obrigatório em produção. |
| **Tampering** | Alteração de parâmetros de autorização ou SQL Injection em queries de busca. | CSRF HMAC vinculado a `client_id`/`redirect_uri`/`code_challenge`; 100% das queries via Dapper parametrizado. |
| **Repudiation** | Uso anônimo ou abuso sem rastreabilidade de qual usuário chamou qual ferramenta. | `oauth_usage_logs` grava `user_id`, `actor_label`, `client_id`, `mcp_method`, `status_code` e timestamp. |
| **Information Disclosure** | Vazamento de senhas em backup ou exposição de `MCP_API_KEY` em logs de URL. | `PBKDF2-SHA256` + tokens hasheados (`SHA-256`) + `chmod 600` em backups + `ALLOW_QUERY_API_KEY=false` por padrão. |
| **Denial of Service** | Exaustão de RAM/CPU na VM de 1 GB via flood de requisições ou fila de conexões. | `FixedWindow` por IP com `QueueLimit = 0` (`429` imediato), limite de 30 versos em `parse_verse`, limite de 5 versos em `get_cross_references` e paginação com teto (`limit`). |
| **Elevation of Privilege** | Cadastro não autorizado em instância privada ou reuso de convite expirado. | `OAUTH_REGISTRATION_MODE` (`open`/`invite_only`/`closed`), controle atômico de `uses_count < max_uses` em `oauth_invites` e validação de `is_active`. |
