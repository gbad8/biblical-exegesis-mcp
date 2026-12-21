# Política de Segurança — Biblical Exegesis MCP Server

## 1. Versões Suportadas

| Versão | Suporte de Segurança |
| :--- | :---: |
| `2.4.x` (atual — OAuth 2.1 + PKCE) | Suportada |
| `< 2.4.0` | Sem suporte (atualize para `2.4.x`) |

---

## 2. Como Reportar uma Vulnerabilidade

**Não abra uma Issue pública** para falhas de segurança envolvendo autenticação OAuth 2.1, validação JWT, bypass de API Key, injeção SQL, CSRF ou vazamento de credenciais.

Para reportar de forma responsável:
1. Utilize o recurso **GitHub Security Advisories** ("Report a vulnerability") na aba *Security* do repositório `gbad8/biblical-exegesis-mcp`.
2. Inclua na descrição:
   - Componente ou endpoint afetado (`/mcp`, `/oauth/*`, `ApiKeyAuthMiddleware`, `OAuthCrypto`, scripts OCI, etc.);
   - Passos reproduzíveis (curl, payload ou teste unitário);
   - Impacto estimado e, se possível, sugestão de mitigação.
3. Prazo alvo de resposta inicial: até **72 horas**; correção e release prioritária para vulnerabilidades críticas/altas.

---

## 3. Controles de Segurança Implementados

Para a especificação técnica detalhada, consulte [`docs/technical/SECURITY_AND_OAUTH.md`](docs/technical/SECURITY_AND_OAUTH.md). Em resumo, o servidor aplica:

- **OAuth 2.1 + PKCE (`S256` obrigatório):** sem fluxo implícito, sem `plain`, códigos de autorização de uso único com expiração curta e armazenados apenas como hash SHA-256.
- **Armazenamento de senhas:** `PBKDF2-SHA256` com `100.000` iterações e salt aleatório de 16 bytes por usuário (`CryptographicOperations.FixedTimeEquals`).
- **Tokens:** Access Tokens JWT `HS256` de curta duração (padrão `60 min`) + Refresh Tokens rotativos (padrão `30 dias`) armazenados exclusivamente como hash SHA-256 no PostgreSQL.
- **Proteção CSRF stateless:** tokens assinados com HMAC-SHA256 vinculados a `client_id`, `redirect_uri` e `code_challenge` (validade 20 min), imunes a bloqueios de cookie em popups OAuth.
- **Revogação rápida:** bloqueio via `scripts/users-oci.sh disable` revoga todos os refresh tokens imediatamente e invalida JWTs ativos em no máximo `60s` (TTL do cache `is_active`).
- **Rate Limiting nativo (.NET 10):** janelas fixas por IP (`mcp-fixed` e `oauth-strict`) com `QueueLimit = 0` (`HTTP 429` imediato), respeitando `ForwardedHeaders` do proxy reverso.
- **Prevenção de SQL Injection:** 100% das consultas utilizam parâmetros vinculados via Dapper/Npgsql.

---

## 4. Boas Práticas Obrigatórias para Operadores em Produção

- **Nunca versione `.env`:** o arquivo `.env` está no `.gitignore`; use `.env.example` como modelo.
- **Gere chaves fortes:** crie `MCP_API_KEY` e `OAUTH_SIGNING_SECRET` com `openssl rand -hex 32`.
- **Prefira HTTPS obrigatório:** em produção, exponha o servidor exclusivamente atrás de TLS (Caddy 2 ou Nginx + Let's Encrypt), mantendo a porta `8080` restrita à rede Docker interna ou `127.0.0.1`.
- **Mantenha `ALLOW_QUERY_API_KEY=false`:** só habilite se um cliente legado não suportar cabeçalho `Authorization` ou OAuth 2.1, pois chaves em query string podem aparecer em logs de proxy.
- **Controle o cadastro:** use `OAUTH_REGISTRATION_MODE=invite_only` ou `closed` se desejar restringir o acesso a um grupo específico de alunos ou pesquisadores.
- **Proteja backups:** `scripts/backup-db.sh` aplica `chmod 600` automaticamente porque o dump inclui as tabelas `oauth_*` (hashes de senhas, clientes e logs de auditoria).
