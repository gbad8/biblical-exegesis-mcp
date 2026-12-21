# Guia de Contribuição — Biblical Exegesis MCP Server

Obrigado pelo interesse em contribuir com o **Biblical Exegesis MCP Server**! Este documento define o ambiente de desenvolvimento, padrões técnicos, regras de licenciamento e o fluxo para abrir Pull Requests.

---

## 1. Premissas Inegociáveis do Projeto

Antes de abrir um PR ou propor uma nova funcionalidade, respeite estes 4 pilares:

1. **Zero Alucinação (Determinismo Absoluto):** O servidor nunca deve "chutar" códigos Strong, morfologia, lemas ou variantes textuais. Se um token não puder ser alinhado com segurança (ex.: os `273` tokens `untagged_f35_variant` na Família 35), ele deve permanecer explicitamente sem tag.
2. **Isolamento Total em Docker:** Nenhum passo de build, ETL, execução ou teste deve exigir instalação de .NET SDK ou PostgreSQL diretamente no host Linux/macOS/Windows.
3. **Política 100% Commercial-Safe em Datasets:** Todo novo dataset ingerido em [`datasets.json`](src/BiblicalExegesisMcp.Etl/datasets.json) **deve** ser **Domínio Público**, **CC0**, **CC BY 4.0** ou equivalente permissivo. Datasets sob cláusulas **`NC` (NonCommercial)**, **`ND`** ou **`GPL`** (ex.: Rahlfs 1935 `CC BY-NC-SA`, Swete `GPL-3.0`, textos proprietários como ESV) são **estritamente proibidos**. Veja [`docs/architecture/adr/ADR-003-commercial-safe-licensing-policy.md`](docs/architecture/adr/ADR-003-commercial-safe-licensing-policy.md).
4. **Orçamento de Memória para OCI Always Free (1 GB RAM):** Evite dependências pesadas em memória, caches ilimitados ou carregamento de datasets inteiros em RAM quando streaming (`NpgsqlBinaryImporter`) ou queries indexadas no PostgreSQL resolverem o problema.

---

## 2. Preparando o Ambiente Local

```bash
# 1. Clonar o repositório e criar .env local
git clone https://github.com/gbad8/biblical-exegesis-mcp.git
cd biblical-exegesis-mcp
cp .env.example .env

# 2. Subir PostgreSQL 17
docker compose up -d db

# 3. Rodar ETL completo (os arquivos baixados ficam em cache no volume Docker)
docker compose --profile etl run --rm --build etl

# 4. Subir servidor MCP em http://localhost:8080/mcp
docker compose up -d --build mcp-server

# 5. Conferir saúde e contagens dos 20 datasets
curl http://localhost:8080/health
```

---

## 3. Executando os Testes (Obrigatório Antes de Todo PR)

A suíte conta com **94 testes xUnit** executados em container isolado:

```bash
docker build -f Dockerfile.test -t biblical-exegesis-mcp-tests . \
  && docker run --rm biblical-exegesis-mcp-tests
```

Nenhum PR será aceito com avisos de compilação críticos ou falhas na suíte de testes. Para detalhes das 8 classes de teste, consulte [`docs/technical/TESTING_STRATEGY.md`](docs/technical/TESTING_STRATEGY.md).

---

## 4. Organização dos Projetos (.NET 10)

| Projeto | Responsabilidade | Regra de Dependência |
| :--- | :--- | :--- |
| `BiblicalExegesisMcp.Domain` | Modelos imutáveis, normalizadores (Grego/Hebraico/Strong), decodificadores morfológicos (Robinson/OSHM), parser de referências, aliases PT→EN e `StudyTemplates`. | **Zero dependências externas** (não referencia Npgsql, Dapper ou ASP.NET). |
| `BiblicalExegesisMcp.Infrastructure` | `PostgresConnectionFactory` e repositórios SQL via Dapper (`ExegesisRepository`, `OAuthRepository`). | Referencia apenas `Domain`. |
| `BiblicalExegesisMcp.Etl` | Download versionado por commit SHA, 14 parsers XML/TSV/ZIP e carga via `COPY` binário em streaming. | Referencia `Domain` e `Infrastructure`. |
| `BiblicalExegesisMcp.Server` | ASP.NET Core 10, transporte MCP Streamable HTTP (`Stateless`), 13 Tools, 5 Prompts, OAuth 2.1 + PKCE, Rate Limiter e formatadores Markdown. | Referencia `Domain` e `Infrastructure`. |
| `BiblicalExegesisMcp.Tests` | Testes unitários xUnit de domínio, parsers, SQL builders, prompts e OAuth/criptografia. | Referencia todos os projetos acima. |

---

## 5. Como Adicionar Novas Funcionalidades

### Adicionando uma nova Ferramenta MCP
1. Modele os tipos de retorno em `Domain/Models/DomainModels.cs`.
2. Implemente a consulta parametrizada (sempre prevenindo SQL injection) em `Infrastructure/Repositories/` usando índices existentes ou nova migração idempotente `db/init/00N_*.sql`.
3. Crie o formatador Markdown determinístico em `Server/Formatting/`.
4. Exponha o método com `[McpServerTool(Name = "...")]` e `[Description(...)]` claros em `Server/Tools/ExegesisTools.cs`.
5. Adicione testes unitários em `BiblicalExegesisMcp.Tests/`.
6. Atualize a documentação correspondente: [`docs/product/FEATURES_OVERVIEW.md`](docs/product/FEATURES_OVERVIEW.md), [`docs/product/FEATURES_DETAILED.md`](docs/product/FEATURES_DETAILED.md) e [`README.md`](README.md).

### Adicionando uma nova Migração SQL
- Crie o arquivo sequencial em `db/init/` (ex.: `006_nome.sql`) usando sempre `CREATE TABLE IF NOT EXISTS`, `ADD COLUMN IF NOT EXISTS` e `CREATE INDEX IF NOT EXISTS`.
- **Nunca** altere o ETL para truncar tabelas `oauth_*` (`oauth_users`, `oauth_invites`, `oauth_clients`, `oauth_auth_codes`, `oauth_refresh_tokens`, `oauth_usage_logs`).

---

## 6. Padrão de Commits e Pull Requests

Utilizamos **Conventional Commits** em inglês ou português claro:
- `feat:` nova funcionalidade (ex.: `feat: add semantic domain lookup tool`)
- `fix:` correção de bug (ex.: `fix(etl): handle empty verse lines in VPL parser`)
- `docs:` atualização de documentação
- `test:` adição ou ajuste de testes
- `refactor:` refatoração sem mudança de comportamento
- `chore:` tarefas de CI/Docker/dependências

Antes de abrir o PR, confirme:
- [ ] Nenhum segredo (`.env`, senhas, tokens DuckDNS ou chaves JWT) está no diff.
- [ ] Todos os testes passam via `Dockerfile.test`.
- [ ] Novos datasets (se houver) estão fixados por commit SHA em `datasets.json` e possuem licença commercial-safe documentada.
- [ ] `CHANGELOG.md` e `docs/` foram atualizados quando aplicável.
