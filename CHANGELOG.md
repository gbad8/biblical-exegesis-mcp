# Changelog

Todas as mudanças relevantes deste projeto são documentadas neste arquivo, seguindo o padrão [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/) e [Versionamento Semântico (SemVer)](https://semver.org/lang/pt-BR/).

---

## [2.4.0] — 2026-12-19

### Adicionado
- **Provedor OAuth 2.1 + PKCE nativo (`Bloco 4`)** compatível com **Gemini Web**:
  - Descoberta automática RFC 9728 (`/.well-known/oauth-protected-resource` e `/mcp`), RFC 8414 (`/.well-known/oauth-authorization-server`) e `/.well-known/openid-configuration`.
  - Registro Dinâmico de Clientes RFC 7591 (`/oauth/register`), autorização web com PKCE `S256` obrigatório (`/oauth/authorize`), emissão/rotação de tokens (`/oauth/token`) e revogação (`/oauth/revoke`).
  - Autocadastro configurável via `OAUTH_REGISTRATION_MODE` (`open`, `invite_only`, `closed`), hash `PBKDF2-SHA256` (100.000 iterações), JWT `HS256` (1h), Refresh Tokens rotativos (30d) e CSRF HMAC stateless.
- **Migração `005_oauth_users.sql`** aplicada de forma idempotente no startup do servidor (6 tabelas `oauth_*` nunca truncadas pelo ETL).
- **Auditoria de uso assíncrona** (`oauth_usage_logs`) e script administrativo [`scripts/users-oci.sh`](scripts/users-oci.sh) (`list`, `stats`, `recent`, `disable`, `enable`, `invite-create`, `invites`).
- **Coexistência híbrida** entre OAuth 2.1 (Gemini Web) e `MCP_API_KEY` estático (Antigravity / Gemini CLI), com cache de revogação de 60s e cabeçalho `WWW-Authenticate` RFC 9728 em respostas `401`.
- **Topologia Nginx compartilhado** via [`docker-compose.nginx.yml`](docker-compose.nginx.yml) (expondo apenas `127.0.0.1:8080`).
- **Suíte completa de documentação** sob [`docs/`](docs/INDEX.md) e governança (`LICENSE`, `CHANGELOG.md`, `CONTRIBUTING.md`, `SECURITY.md`).

### Alterado
- [`README.md`](README.md) expandido com guia completo categorizado para as 13 ferramentas, 5 roteiros exegéticos, 20 datasets e OAuth 2.1.

---

## [2.3.0] — 2026-12-18

### Adicionado
- **5 Roteiros Exegéticos (`Bloco 3`)** expostos simultaneamente como `[McpServerPrompt]` nativos e pela 13ª ferramenta `get_study_template`: `exegese_pericope`, `estudo_palavra`, `aparato_critico`, `panorama_entidade` e `preparo_expositivo`.
- **Rate Limiting nativo (.NET 10)** por IP com `FixedWindow` (`QueueLimit = 0`, `HTTP 429` imediato, `/health/live` isento) e `ForwardedHeaders` para proxy reverso.
- **Automação de deploy na Oracle Cloud Always Free (OCI):** [`scripts/setup-oci.sh`](scripts/setup-oci.sh), [`scripts/deploy-oci.sh`](scripts/deploy-oci.sh), [`scripts/backup-db.sh`](scripts/backup-db.sh), [`Caddyfile`](Caddyfile), [`docs/DEPLOY_OCI.md`](docs/DEPLOY_OCI.md) e workflow GitHub Actions multi-arch (`amd64`/`arm64`) no GHCR ([`.github/workflows/docker-publish.yml`](.github/workflows/docker-publish.yml)).

### Corrigido
- **Timeout do ETL na OCI 1 GB RAM (`VM.Standard.E2.1.Micro`):** aumentado `CommandTimeout` do Npgsql para `600s`, ativado `KeepAlive = 30s`, `SET LOCAL synchronous_commit = off` e `ANALYZE` completo ao final do `COPY` binário.

---

## [2.2.0] — 2026-12-18

### Adicionado
- **4 novos datasets 100% commercial-safe (`Bloco 2`, migração `004_bloco2_datasets.sql`):**
  - **OpenBible.info Cross-References** (`344.799` pares ponderados por votos, CC BY 4.0, sem texto ESV).
  - **STEPBible `TIPNR`** (`4.288` pessoas, lugares e entidades com genealogias + `32.072` vínculos versículo-entidade, CC BY 4.0) + catálogo de ~150 aliases PT→EN (`PortugueseEntityAliases`).
  - **Septuaginta Grega de Brenton (`eBible grcbrent`)** (`28.280` versos: `22.365` protocanônicos + `5.915` deuterocanônicos, Domínio Público).
  - **STEPBible `TVTMS`** (`4.232` deslocamentos de versificação Standard ↔ LXX, CC BY 4.0).
- **4 novas ferramentas MCP:** `get_cross_references`, `lookup_entity`, `get_lxx_verse` e `search_lxx`.

---

## [2.1.0] — 2026-12-18

### Adicionado
- **4 ferramentas analíticas (`Bloco 1`, migração `003_analytics_indexes.sql`):** `diff_editions`, `search_cooccurrences`, `search_morphology` (com tradutor gramatical PT/EN `MorphPatternTranslator`) e `vocabulary_stats` (densidade lexical e *hapax legomena*).
- **Materialização completa de variantes TAGNT (Colunas 6/7)** e **`1.309` leituras *Ketiv*** embutidas em `Q(K)`/`Q(k)` no `TahotParser`.

### Melhorado
- **Alinhador Família 35 em 5 níveis** + divisão automática de 403 tokens fundidos por travessão (`—`/`–`): elevou a cobertura de alinhamento determinístico para **`99,81%` em Strong/lema** e **`99,74%` em morfologia** (reduzindo tokens sem tag de `2.329` para `273`, preservando zero alucinação).

---

## [2.0.0] — 2026-11-25

### Adicionado
- **Antigo Testamento Massorético completo (39 livros, migração `002_ot_schema.sql`):**
  - **STEPBible `TAHOT`** (`306.943` tokens WLC/Leningrado em Hebraico e Aramaico Bíblico com morfologia **OSHM/TEHMC**).
  - **OpenScriptures `BrownDriverBriggs.xml` (`12.297` verbetes BDB)**, **`HebrewStrong.xml` (`8.674`)**, **`LexicalIndex.xml`** e metadados CC BY 4.0 do **`TBESH` (`11.682`)**.
  - Normalizador hebraico (`HebrewNormalizer`), decodificador `OshmMorphDecoder` e expansão do catálogo para todos os **66 livros**.

### Alterado
- Projeto renomeado de *Greek NT Exegesis MCP* para **Biblical Exegesis MCP Server** (`BiblicalExegesisMcp`).
- Otimização de consumo de memória do PostgreSQL 17 e .NET 10 para execução estável na VM gratuita de 1 GB RAM da Oracle Cloud.

---

## [1.0.0] — 2026-11-25

### Adicionado
- Versão inicial do servidor MCP em **C# / .NET 10 (LTS)** + **PostgreSQL 17 (`pg_trgm` + `unaccent`)**, 100% containerizado via Docker Compose.
- Ingestão do Novo Testamento Grego: **Família 35 (padrão NT)**, **TAGNT** (`TR`, `Byz`, `NA28`, `SBL`), **Strong's Greek XML**, **TBESG**, **Abbott-Smith TEI XML** e **TFLSJ (LSJ completo)**.
- 4 ferramentas MCP fundacionais: `lookup_strong`, `search_lemma`, `word_occurrences` e `parse_verse` com morfologia de Robinson decodificada em português.
