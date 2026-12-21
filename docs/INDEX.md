# Central de Documentação — Biblical Exegesis MCP Server

Bem-vindo à documentação completa de Engenharia de Software do **Biblical Exegesis MCP Server (`v2.4.0`)**. Os documentos estão organizados segundo o modelo **Diátaxis** e separados por público-alvo para garantir **fonte única de verdade** sem redundância.

---

## Navegação Rápida por Perfil

| Perfil | Comece por aqui | Aprofundamento |
| :--- | :--- | :--- |
| **Estudante de Teologia / Usuário Final** | [README.md](../README.md) · [Catálogo Resumido de Features](product/FEATURES_OVERVIEW.md) | [Casos de Uso](product/REQUIREMENTS_AND_USE_CASES.md) · [Especificação Detalhada das Features](product/FEATURES_DETAILED.md) |
| **Desenvolvedor (.NET / PostgreSQL)** | [Arquitetura](architecture/ARCHITECTURE.md) · [Modelo de Dados](architecture/DATA_MODEL.md) | [Referência MCP & HTTP](technical/MCP_AND_HTTP_REFERENCE.md) · [Estratégia de Testes](technical/TESTING_STRATEGY.md) · [CONTRIBUTING.md](../CONTRIBUTING.md) |
| **Arquiteto / Auditor Técnico-Jurídico** | [Arquitetura (C4)](architecture/ARCHITECTURE.md) · [ADRs](architecture/adr/README.md) | [ETL & Licenças Commercial-Safe](architecture/ETL_AND_DATASETS.md) · [Segurança & OAuth 2.1](technical/SECURITY_AND_OAUTH.md) |
| **DevOps / Administrador OCI** | [Guia de Deploy OCI](DEPLOY_OCI.md) · [Runbook Operacional](operations/OPERATIONS_RUNBOOK.md) | [Referência `.env` e Endpoints](technical/MCP_AND_HTTP_REFERENCE.md) · [SECURITY.md](../SECURITY.md) |

---

## Inventário Completo da Documentação

### 1. Governança e Raiz do Repositório
- **[README.md](../README.md)** — Apresentação geral, acervo acadêmico, guia prático de perguntas, execução local e conexão nos clientes MCP.
- **[CHANGELOG.md](../CHANGELOG.md)** — Histórico detalhado de versões (`v1.0.0` → `v2.4.0`) no padrão Keep a Changelog.
- **[CONTRIBUTING.md](../CONTRIBUTING.md)** — Setup local em Docker, padrões .NET 10, política de licenças e checklist de Pull Request.
- **[SECURITY.md](../SECURITY.md)** — Política de reporte de vulnerabilidades e checklist de hardening em produção.
- **[LICENSE](../LICENSE)** — Licença MIT do código-fonte + nota de atribuição dos 20 datasets abertos.

### 2. Produto, Requisitos e Features (`docs/product/`)
- **[Requisitos e Casos de Uso (`REQUIREMENTS_AND_USE_CASES.md`)](product/REQUIREMENTS_AND_USE_CASES.md)** — Visão "Zero Alucinação", 4 personas, Requisitos Funcionais (`RF-01..RF-18`), Não-Funcionais (`RNF-01..RNF-10`), diagrama Mermaid e 14 Casos de Uso formais (`UC-01..UC-14`).
- **[Catálogo Resumido de Features (`FEATURES_OVERVIEW.md`)](product/FEATURES_OVERVIEW.md)** — Visão executiva dos 6 macro-domínios, matriz rápida de capacidades e cobertura canônica completa.
- **[Especificação Detalhada de Features (`FEATURES_DETAILED.md`)](product/FEATURES_DETAILED.md)** — Especificação profunda de todas as **13 ferramentas MCP**, dos **5 roteiros exegéticos** e dos módulos transversais (normalização, morfologia, alinhamento F35 e OAuth).

### 3. Arquitetura, Banco de Dados e ETL (`docs/architecture/`)
- **[Arquitetura de Software (`ARCHITECTURE.md`)](architecture/ARCHITECTURE.md)** — Modelo C4 (C1 Contexto, C2 Contêineres, C3 Componentes), diagramas de sequência (MCP e OAuth 2.1), orçamento real de memória (`196 MiB` RAM) e atributos de qualidade.
- **[Modelo de Dados (`DATA_MODEL.md`)](architecture/DATA_MODEL.md)** — Diagrama ER das **21 tabelas** PostgreSQL 17, dicionário de campos, estratégia de índices (`pg_trgm`, parciais, `GIN`) e ciclo de vida das 5 migrações (`001`–`005`).
- **[Pipeline ETL e Licenciamento (`ETL_AND_DATASETS.md`)](architecture/ETL_AND_DATASETS.md)** — Fluxo `NpgsqlBinaryImporter`, 14 parsers, algoritmo de alinhamento Família 35 em 5 níveis (`99,81%`), materialização *Ketiv* e auditoria legal commercial-safe das 20 fontes.
- **[Registros de Decisão Arquitetural (`adr/README.md`)](architecture/adr/README.md)** — 6 ADRs no formato MADR documentando os "porquês" de stack, texto-padrão F35, política de licenças, OAuth 2.1, otimização OCI 1 GB RAM e padrão dual Prompt+Tool.

### 4. Contratos Técnicos, Segurança e Qualidade (`docs/technical/`)
- **[Referência MCP & HTTP (`MCP_AND_HTTP_REFERENCE.md`)](technical/MCP_AND_HTTP_REFERENCE.md)** — Especificação dos 12 endpoints HTTP, transporte MCP Streamable HTTP, códigos de erro e catálogo completo de variáveis `.env`.
- **[Segurança e OAuth 2.1 (`SECURITY_AND_OAUTH.md`)](technical/SECURITY_AND_OAUTH.md)** — Fluxo RFC 9728/8414/7591 + PKCE `S256`, primitivas criptográficas, revogação, rate limiting, auditoria e análise STRIDE.
- **[Estratégia de Testes (`TESTING_STRATEGY.md`)](technical/TESTING_STRATEGY.md)** — Mapa das 8 suítes xUnit (`94` testes), execução em container, protocolo E2E e garantias de zero alucinação.

### 5. Deploy e Operação (`docs/operations/` + `docs/DEPLOY_OCI.md`)
- **[Guia de Deploy OCI (`DEPLOY_OCI.md`)](DEPLOY_OCI.md)** — Provisionamento passo a passo na Oracle Cloud Always Free + DuckDNS + HTTPS.
- **[Runbook Operacional (`OPERATIONS_RUNBOOK.md`)](operations/OPERATIONS_RUNBOOK.md)** — Topologias Caddy vs. Nginx compartilhado, gestão de usuários (`users-oci.sh`), backup/restore, rotação de segredos e troubleshooting de incidentes reais.
