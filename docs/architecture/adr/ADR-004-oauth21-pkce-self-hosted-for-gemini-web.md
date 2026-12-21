# ADR-004 — Provedor OAuth 2.1 + PKCE Próprio para Compatibilidade com Gemini Web

- **Status:** Aceita
- **Data:** 2026-12-19

## Contexto

Ao conectar o servidor remoto (`https://mcp-exegesis.duckdns.org/mcp`) ao **Gemini Web**, o cliente do Google rejeitou a autenticação estática via `Authorization: Bearer <MCP_API_KEY>`, exigindo **OAuth 2.1 padrão** (RFC 9728 Protected Resource Metadata + RFC 8414 Authorization Server Metadata + RFC 7591 Dynamic Client Registration + PKCE `S256`). Além disso, o operador deseja saber quem está utilizando o servidor, controlar o cadastro (aberto, por convite ou fechado) e revogar contas se necessário — tudo sem estourar a VM gratuita de 1 GB RAM.

## Decisão

Implementar um **provedor OAuth 2.1 + PKCE embutido** diretamente no `BiblicalExegesisMcp.Server` (`Server/Auth/*`), persistido em 6 novas tabelas PostgreSQL (`005_oauth_users.sql`) **nunca truncadas pelo ETL**, coexistindo com `MCP_API_KEY` estático para clientes CLI/IDE (Antigravity, Gemini CLI):
- Descoberta RFC 9728 / RFC 8414 + DCR RFC 7591 (`/oauth/register`).
- PKCE `S256` obrigatório; senhas com `PBKDF2-SHA256` (100k iterações); JWT `HS256` (1h); Refresh Token rotativo (30d) com hash SHA-256 no banco; CSRF HMAC-SHA256 stateless (imune a bloqueio de cookies em popups OAuth).
- Cache em memória de `is_active` com TTL de `60s` para revogação quase imediata sem sobrecarregar o PostgreSQL.
- Auditoria assíncrona (`Task.Run`) em `oauth_usage_logs` + CLI operacional `scripts/users-oci.sh`.

## Alternativas Consideradas

- **Deixar o servidor aberto (sem autenticação):** impediria identificar usuários, limitar cadastro ou revogar abusos.
- **Subir Keycloak / Authentik / Authelia:** Keycloak consome ~`500–800 MiB` de RAM sozinho, inviabilizando a VM de 1 GB RAM da Oracle Cloud.
- **Auth0 / Clerk (SaaS):** cria dependência externa, limites de plano gratuito e não oferece DCR RFC 7591 transparente sem configuração complexa.

## Consequências

- **Positivas:** vinculação nativa aprovada e validada no Gemini Web; custo adicional de RAM próximo de zero (`< 5 MiB`); controle total sobre modos `open`, `invite_only` e `closed` e auditoria por ferramenta MCP.
- **Negativas / Trade-offs:** responsabilidade direta pela manutenção da camada criptográfica/OAuth (mitigada pelo uso exclusivo de `System.Security.Cryptography` nativo do `.NET 10` e testes unitários/E2E dedicados).
