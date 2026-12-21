# ADR-001 — Stack em C#/.NET 10 LTS + PostgreSQL 17 + Isolamento Docker

- **Status:** Aceita
- **Data:** 2026-11-25

## Contexto

O projeto precisa hospedar um servidor MCP remoto via Streamable HTTP atendendo consultas lexicográficas, morfológicas, trigramas fuzzy (em Grego politônico, Hebraico e transliteração ASCII), concordâncias e grafos de referências cruzadas (~`1 milhão+` de registros), mantendo baixo consumo de RAM para rodar 24/7 na Oracle Cloud Always Free e zero instalação de runtimes no host Linux.

## Decisão

Adotar:
1. **C# / .NET 10 (LTS)** com ASP.NET Core 10, SDK oficial `ModelContextProtocol.AspNetCore` e acesso a dados via **Dapper + Npgsql** (sem Entity Framework Core pesado).
2. **PostgreSQL 17 (Alpine)** com extensões nativas **`pg_trgm`** e **`unaccent`** para busca fuzzy, `GIN` em arrays e `tsvector`.
3. **Docker / Docker Compose** para 100% do ciclo (banco, ETL sob demanda via `profiles: ["etl"]`, servidor e testes via `Dockerfile.test`).

## Alternativas Consideradas

- **Python (FastAPI / FastMCP) + SQLite:** excelente prototipação, mas SQLite exige extensões extras para trigramas fuzzy multilíngues + arrays indexados e não oferece `COPY` binário concorrente nem suporte nativo robusto a múltiplas escritas simultâneas de auditoria OAuth sem lock de arquivo.
- **.NET 8 / .NET 9:** .NET 9 é STS (suporte curto) e .NET 8 aproxima-se do fim de ciclo; o usuário definiu explicitamente **.NET 10 LTS** para longevidade.

## Consequências

- **Positivas:** consumo real de apenas `~53 MiB` de RAM no processo `mcp-server`, tipagem forte em tempo de compilação, streaming binário ultrarrápido no ETL e consultas complexas de analytics/co-ocorrência resolvidas inteiramente no motor relacional do PostgreSQL.
- **Negativas / Trade-offs:** exige build multi-stage em container (mitigado por imagens multi-arch pré-compiladas no GHCR).
