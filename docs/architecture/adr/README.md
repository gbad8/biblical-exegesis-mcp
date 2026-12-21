# Registros de Decisão Arquitetural (ADRs)

Esta pasta mantém os **Architecture Decision Records (ADRs)** do **Biblical Exegesis MCP Server** no formato **MADR**, documentando o contexto, as alternativas avaliadas e as consequências de cada decisão estrutural do sistema.

---

## Índice de ADRs

| ADR | Título | Status | Data |
| :--- | :--- | :---: | :---: |
| [ADR-001](ADR-001-stack-dotnet10-postgres17-docker.md) | Stack em C#/.NET 10 LTS + PostgreSQL 17 + Isolamento Docker | Aceita | 2026-11-25 |
| [ADR-002](ADR-002-nt-text-defaults-f35-and-tagnt.md) | Família 35 como Padrão NT + TAGNT + Alinhamento Conservador em 5 Níveis | Aceita | 2026-12-18 |
| [ADR-003](ADR-003-commercial-safe-licensing-policy.md) | Política Estrita de Licenciamento Commercial-Safe para Datasets | Aceita | 2026-12-18 |
| [ADR-004](ADR-004-oauth21-pkce-self-hosted-for-gemini-web.md) | Provedor OAuth 2.1 + PKCE Próprio para Compatibilidade com Gemini Web | Aceita | 2026-12-19 |
| [ADR-005](ADR-005-oci-always-free-1gb-ram-optimization.md) | Otimização para Oracle Cloud Always Free (VM `E2.1.Micro` 1 GB RAM) | Aceita | 2026-12-18 |
| [ADR-006](ADR-006-study-templates-dual-prompt-and-tool-pattern.md) | Exposição Dual dos Roteiros Exegéticos (MCP Prompts + Tool `get_study_template`) | Aceita | 2026-12-18 |

---

## Template para Novos ADRs (MADR)

```markdown
# ADR-NNN — Título Curto da Decisão

- **Status:** Proposta | Aceita | Substituída por ADR-XXX
- **Data:** AAAA-MM-DD

## Contexto
Qual problema técnico ou de produto motivou a decisão?

## Decisão
O que foi escolhido e como se integra ao sistema?

## Alternativas Consideradas
- Alternativa A — prós e contras.
- Alternativa B — prós e contras.

## Consequências
- **Positivas:** ...
- **Negativas / Trade-offs:** ...
```
