# Biblical Exegesis MCP Server

![.NET 10 LTS](https://img.shields.io/badge/.NET-10%20LTS-512BD4?logo=dotnet)
![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17%20(pg__trgm%20%2B%20unaccent)-4169E1?logo=postgresql&logoColor=white)
![MCP](https://img.shields.io/badge/MCP-Streamable%20HTTP-0A7EA4)
![Docker](https://img.shields.io/badge/Docker-Multi--Arch%20(amd64%2Farm64)-2496ED?logo=docker&logoColor=white)

Servidor **Model Context Protocol (MCP)** dedicado à **exegese acadêmica de toda a Bíblia (66 livros)** — **Antigo Testamento Massorético (Hebraico e Aramaico Bíblico)** e **Novo Testamento Grego (Família 35 + Textus Receptus e variantes)** — construído em **C# / .NET 10 (LTS)** e **PostgreSQL 17**, 100% isolado via **Docker Compose** e otimizado para rodar localmente ou na **Oracle Cloud Always Free (OCI — inclusive na VM `E2.1.Micro` de 1 GB de RAM)**.

O objetivo do projeto é conectar clientes de IA (Gemini, Antigravity, Gemini CLI e clientes MCP) a um motor lexicográfico, morfológico e de concordância determinístico — garantindo **zero alucinação** em definições, ocorrências textuais, códigos de Strong (`Hxxxx` e `Gxxxx`), raízes semíticas e análises morfológicas (**OSHM/TEHMC** no AT e **Robinson** no NT).

---

## O que você pode perguntar (Exemplos de Uso)

### 1. Exegese e análise palavra por palavra — AT e NT (`parse_verse`)
- **AT Hebraico (TM padrão):** *"Faça a análise morfológica completa de Gênesis 1:1–3 no Texto Massorético."*
- **AT Aramaico Bíblico:** *"Analise Daniel 7:13 em aramaico bíblico, identificando os binyanim (Peal, etc.)."*
- **Notas Massoréticas (Qere/Ketiv e BHS):** *"Mostre Gênesis 27:3 e Salmos 22:16 com notas de Qere/Ketiv, variantes e numeração da BHS."*
- **NT Grego (Família 35 padrão + TR):** *"Analise João 1:1–5 na Família 35 e compare 1 João 5:7–8 entre Família 35, Textus Receptus, Bizantino e NA28."*

### 2. Estudo lexical aprofundado — BDB, Abbott-Smith, LSJ e Strong (`lookup_strong`)
- **AT (`Hxxxx`):** *"Dê o estudo léxico completo de `H2617` (חֶסֶד) e `H1254` (בָּרָא) com raiz, TWOT, Strong Hebraico e o verbete integral do Brown-Driver-Briggs (BDB)."*
- **NT (`Gxxxx`):** *"Mostre `G3056` (λόγος) com TBESG, Strong, Abbott-Smith (equivalentes hebraicos LXX e sinônimos) e o verbete integral do LSJ."*

### 3. Descoberta de lemas em Hebraico, Aramaico ou Grego (`search_lemma`)
- **Hebraico sem vogais (niqqud):** *"Procure por `בראשית`, `חסד` ou `אלהים`."*
- **Grego sem acentos/espíritos:** *"Procure por `λογος` ou `αγαπη`."*
- **Transliteração ou glosa em inglês:** *"Busque termos do AT para `covenant` (`testament="ot"`) ou do NT para `grace` (`testament="nt"`)."*

### 4. Concordância completa no AT e no NT (`word_occurrences`)
- *"Liste todas as ocorrências de `H1254` (בָּרָא) em Gênesis no Texto Massorético com forma destacada e análise OSHM."*
- *"Mostre todas as ocorrências de `G0026` (ἀγάπη) em 1 Coríntios na Família 35 ou no Textus Receptus."*

### 5. Comparação textual entre tradições e Qere/Ketiv (`diff_editions`)
- *"Compare 1 João 5 inteiro entre Família 35 e Textus Receptus, ignorando diferenças puramente ortográficas."*
- *"Mostre todas as divergências entre Família 35 e NA28 em Mateus 1."*
- *"Compare a leitura Qere (TM) com o texto consonantal Ketiv em Gênesis 27."*

### 6. Busca de co-ocorrência temática (`search_cooccurrences`)
- *"Onde `χάρις` (`G5485`) e `πίστις` (`G4102`) aparecem juntas em Romanos?"*
- *"Encontre todos os versículos em Salmos onde `חֶסֶד` (`H2617`) e `אֶמֶת` (`H0571`) ocorrem juntas (ou em uma janela de ±2 versículos)."*

### 7. Busca morfológica avançada (`search_morphology`)
- *"Liste todos os verbos no imperativo aoristo passivo em Romanos."*
- *"Encontre todas as ocorrências do verbo `שׁוּב` (`H7725`) no binyan Hiphil em Isaías."*
- *"Busque particípios perfeitos passivos (`V-RPP`) em Efésios ou verbos *wayyiqtol* em Gênesis 1."*

### 8. Estatísticas lexicais e *Hapax Legomena* (`vocabulary_stats`)
- *"Quais são todos os *hapax legomena* do NT que aparecem em 1 Timóteo?"*
- *"Liste os 20 lemas mais frequentes em João 1 (excluindo artigos, conjunções e preposições) e a densidade lexical do capítulo."*

### 9. Referências cruzadas e citações AT ↔ NT (`get_cross_references`)
- *"Quais passagens do Novo Testamento fazem referência a Gênesis 1:1 ou Isaías 53:5, já exibindo o texto grego?"*
- *"Liste as 15 principais referências cruzadas de Salmos 22:1 ordenadas por relevância."*

### 10. Pessoas, lugares, genealogias e desambiguação (`lookup_entity`)
- *"Quais são os diferentes 'Tiagos' (ou 'Marias' / 'Herodes') mencionados no Novo Testamento?"*
- *"Mostre a genealogia completa de Arão (`H0175`), seus Strongs hebraico/grego e referências."*
- *"Quais pessoas e lugares aparecem em Mateus 2:1?"*

### 11. Septuaginta Grega (LXX) × Texto Massorético (`get_lxx_verse` e `search_lxx`)
- *"Compare Isaías 7:14, Salmos 23:1 e Jeremias 31:31 entre o Texto Massorético (Hebraico) e a Septuaginta (Grego), ajustando automaticamente a versificação da LXX."*
- *"Busque todas as ocorrências de `παρθένος` em Isaías na Septuaginta, ou `σοφία` incluindo os livros deuterocanônicos do Segundo Templo (Sabedoria, Eclesiástico)."*

### 12. Estudos intertestamentários compostos (AT + LXX + NT)
- *"Compare `H2617` (חֶסֶד) no BDB com `G1656` (ἔλεος) e `G5485` (χάρις) no Abbott-Smith, analisando Salmos 23:6 no Texto Massorético e na LXX, e Efésios 2:8–9 na Família 35."*

---

## Fontes de Dados Abertas e Atribuição (100% Livres)

Todo o corpus (20 fontes versionadas em [datasets.json](src/BiblicalExegesisMcp.Etl/datasets.json), **100% livres de cláusulas `NC` ou `GPL`**) é ingerido via `COPY` binário em streaming:

| Escopo | Dataset | Volume Ingerido | Fonte / Licença |
| :---: | :--- | :---: | :--- |
| **AT** | **STEPBible `TAHOT`** (4 arquivos: Gen–Mal) | 306.943 tokens (39 livros, WLC/Leningrado + 1.309 leituras *Ketiv* materializadas) | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **AT** | **OpenScriptures `BrownDriverBriggs.xml` + `LexicalIndex.xml`** | 12.297 verbetes BDB completos + raízes + TWOT | [openscriptures/HebrewLexicon](https://github.com/openscriptures/HebrewLexicon) (Domínio Público / CC BY 4.0) |
| **AT** | **OpenScriptures `HebrewStrong.xml`** | 8.674 verbetes Strong Hebraico/Aramaico | [openscriptures/HebrewLexicon](https://github.com/openscriptures/HebrewLexicon) (Domínio Público / CC BY 4.0) |
| **AT** | **STEPBible `TBESH`** *(somente metadados CC BY 4.0)* | 11.682 códigos `dStrong`, glosas e transliterações | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **LXX** | **Septuaginta Grega de Brenton (`grcbrent`)** | 28.280 versos (22.365 protocanônicos + 5.915 deuterocanônicos) | [eBible.org (`grcbrent`)](https://ebible.org/grcbrent/) (Domínio Público) |
| **LXX** | **STEPBible `TVTMS`** (Versificação Standard ↔ LXX) | 4.232 mapeamentos de deslocamento (ex.: Sl 23 ↔ LXX Sl 22; Jr 31 ↔ LXX Jr 38) | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **NT** | **Família 35 (`f35` — Padrão NT)** | 7.954 versos / 140.258 tokens (`99,81%` Strong/lema e `99,74%` morfologia determinística, zero alucinação) | [eBible.org (`grcf35`)](https://ebible.org/find/details.php?id=grcf35) |
| **NT** | **STEPBible `TAGNT`** (Mat–Jhn + Act–Rev) | 145.593 tokens (`TR`, `Byz`, `NA28`, `SBL`, `WH`, `Treg`, `Tyn` com variantes de substituição materializadas) | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **NT** | **STEPBible `TBESG` & `TFLSJ`** | 11.035 entradas TBESG + 10.957 verbetes LSJ | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **NT** | **Abbott-Smith TEI XML** | 5.896 verbetes (acepções, sinônimos e equivalentes LXX) | [translatable-exegetical-tools/Abbott-Smith](https://github.com/translatable-exegetical-tools/Abbott-Smith) |
| **NT** | **Strong's Greek XML** | 5.624 verbetes originais de Strong | [morphgnt/strongs-dictionary-xml](https://github.com/morphgnt/strongs-dictionary-xml) |
| **AT+NT** | **OpenBible.info Cross-References** *(somente grafo de refs + votos)* | 344.799 pares de referências cruzadas (TSK + ponderação comunitária) | [OpenBible.info](https://www.openbible.info/labs/cross-references/) (CC BY 4.0) |
| **AT+NT** | **STEPBible `TIPNR`** (Pessoas, Lugares, Genealogias) | 4.288 entidades desambiguadas + 32.072 vínculos versículo-entidade | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |

> **Atribuição e Licenciamento (CC BY 4.0 / Domínio Público):**
> - Dados lexicográficos, morfológicos, de entidades (`TIPNR`) e versificação (`TVTMS`) criados por **STEPBible.org** com base no trabalho da **Tyndale House, Cambridge** ([STEPBible.github.io/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data), licença **CC BY 4.0**). Do `TBESH` utilizamos exclusivamente os campos CC BY 4.0 (descartando definições de terceiros e usando o **BDB** completo da OpenScriptures).
> - Grafo de referências cruzadas fornecido por **OpenBible.info** ([openbible.info/labs/cross-references](https://www.openbible.info/labs/cross-references/), licença **CC BY 4.0**), sem inclusão de texto ESV.
> - Septuaginta Grega de Sir Lancelot C. L. Brenton (*Codex Vaticanus*, 1851) via **eBible.org** (**Domínio Público**).

---

## Ferramentas MCP Expostas (`/mcp`)

| Tool | Parâmetros | Descrição |
| :--- | :--- | :--- |
| **`lookup_strong`** | `code`, `detail_level="standard"`, `lsj_offset=0`, `lsj_max_chars=12000` | Aceita `Hxxxx` (Strong Hebraico + raiz + TWOT + **BDB** resumo/full) e `Gxxxx` (TBESG + Strong + **Abbott-Smith** + **LSJ** resumo/full). |
| **`search_lemma`** | `query`, `fuzzy=true`, `limit=15`, `testament="all"` | Busca em Hebraico/Aramaico (sem niqqud/cantilação + raízes), Grego (sem diacríticos + `ς→σ`), transliteração e glosas EN com `pg_trgm`. |
| **`word_occurrences`** | `lemma_or_strong`, `edition=auto`, `book=null`, `limit=30`, `offset=0` | Concordância no AT (`mt` padrão, `ketiv`, `all`) ou no NT (`f35` padrão, `tr`, `byz`, `na28`, `sbl`, `all`), com contexto em negrito e morfologia em português. |
| **`parse_verse`** | `reference`, `edition=auto`, `include_variants=true` | Análise palavra por palavra para os **66 livros** (PT/EN, até 30 versos): **OSHM/TEHMC** + Notas Massoréticas/Qere-Ketiv no AT; **Robinson** + comparação **F35/TR/Byz/NA28** no NT. |
| **`diff_editions`** | `scope`, `edition_a=auto`, `edition_b=auto`, `ignore_orthography=true`, `limit=50`, `offset=0` | Compara livro, capítulo ou faixa entre quaisquer duas tradições (`f35`, `tr`, `byz`, `na28`, `sbl` no NT; `mt` vs `ketiv` no AT), destacando apenas versículos com divergências reais. |
| **`search_cooccurrences`** | `terms`, `window_verses=0`, `edition=auto`, `book=null`, `limit=30`, `offset=0` | Busca 2–3 Strongs ou lemas que ocorrem juntos no mesmo versículo (`0`) ou em uma janela de `±1..3` versículos, com ambos os termos em negrito. |
| **`search_morphology`** | `pattern`, `lemma_or_strong=null`, `edition=auto`, `book=null`, `limit=30`, `offset=0` | Busca por código Robinson/OSHM (`V-APM`, `HVhp`) ou descrição gramatical em PT/EN (`"imperativo aoristo passivo"`, `"hiphil perfeito"`, `"wayyiqtol"`). |
| **`vocabulary_stats`** | `scope`, `mode="top"`, `edition=auto`, `exclude_function_words=true`, `limit=50` | Estatísticas lexicais (densidade, total de palavras, lemas distintos), vocabulário mais frequente e **hapax legomena** (`hapax_testament` e `hapax_book`). |
| **`get_cross_references`** | `reference`, `min_votes=1`, `direction="all"`, `limit=20`, `include_original_text=true`, `edition=auto` | Referências cruzadas ranqueadas por votos (OpenBible/TSK), com filtro `ot_only`/`nt_only` e texto original (TM / F35 / TR). |
| **`lookup_entity`** | `query=null`, `category="all"`, `verse_reference=null`, `include_references=true`, `ref_limit=25` | Pessoas, lugares, genealogias e entidades (`TIPNR`) com desambiguação de homônimos, aliases PT→EN, busca por Strong/Hebraico/Grego ou por versículo. |
| **`get_lxx_verse`** | `reference`, `compare_mt=true`, `include_lexicon_links=true` | Texto grego da Septuaginta (Brenton, Domínio Público) com mapeamento automático `TVTMS` (`Sl 23 ↔ Sl 22`), paralelo com o TM e ponte lexical Abbott-Smith. |
| **`search_lxx`** | `query`, `book=null`, `include_deuterocanonical=false`, `limit=25`, `offset=0` | Busca grega sem acentos na Septuaginta (39 livros protocanônicos por padrão; opção de incluir os 16 livros deuterocanônicos da LXX). |
| **`get_study_template`** | `workflow="list"`, `target=null`, `edition=null`, `edition_b=null` | Entrega roteiros exegéticos passo a passo adaptados ao alvo (AT vs NT), ideal para o **Gemini Web** e clientes que usam apenas Tools. |

### MCP Prompts Exegéticos Nativos (`prompts/list`)
Para clientes com suporte nativo a MCP Prompts (Gemini CLI, Antigravity, VS Code, Claude Desktop), o servidor também expõe os mesmos **5 roteiros** via `[McpServerPrompt]`:
- `exegese_pericope(reference, edition)` — Exegese histórico-gramatical completa (AT com TM+LXX+BDB ou NT com F35+variantes+Abbott-Smith/LSJ).
- `estudo_palavra(query_or_strong, edition)` — Estudo lexical intertestamentário (Strong, BDB/Abbott-Smith/LSJ, ocorrências e ponte LXX).
- `aparato_critico(scope, edition_a, edition_b)` — Crítica textual sistemática (`F35×TR`, `F35×NA28` ou `TM×Ketiv+LXX`).
- `panorama_entidade(name_or_strong)` — Dossiê de pessoa/lugar desambiguado com genealogia e passagens (TIPNR).
- `preparo_expositivo(reference, edition)` — Estrutura expositiva fiel ao texto original, vocabulário dominante e referências cruzadas.

---

## Arquitetura

```mermaid
flowchart LR
    Client["Cliente IA (Gemini / CLI / IDE)"] -->|"HTTPS /mcp (Streamable HTTP)"| Caddy["Caddy 2 (TLS Auto — OCI)"]
    Caddy -->|"HTTP interno :8080"| Server["BiblicalExegesisMcp.Server (.NET 10 LTS)"]
    Server -->|"Dapper + Npgsql"| DB[("PostgreSQL 17 (pg_trgm + unaccent)")]
    ETL["BiblicalExegesisMcp.Etl (profile etl)"] -->|"Streaming Binary COPY"| DB
    Sources["STEPBible (TAHOT/TAGNT/TBESG/TBESH/TFLSJ) + OpenScriptures (BDB/Strong) + Abbott-Smith + eBible (grcf35)"] -->|"Download + Cache"| ETL
```

---

## Execução Local (Docker Compose — Zero Instalação no Host)

```bash
cp .env.example .env

# 1. Subir PostgreSQL 17
docker compose up -d db

# 2. Rodar ETL completo (66 livros: AT TM + NT Grego em ~36s)
docker compose --profile etl run --rm --build etl

# 3. Subir servidor MCP em http://localhost:8080/mcp
docker compose up -d --build mcp-server

# 4. Verificar saúde e contagens
curl http://localhost:8080/health
```

### Testes Unitários em Container (94 testes xUnit)

```bash
docker build -f Dockerfile.test -t biblical-exegesis-mcp-tests . && docker run --rm biblical-exegesis-mcp-tests
```

### Teste Temporário no Gemini Web (Cloudflare Tunnel em Docker)

```bash
docker run -d --rm --name greek-nt-tunnel \
  --network mcp-exegesis_default \
  cloudflare/cloudflared:latest tunnel --no-autoupdate --url http://mcp-server:8080

docker logs greek-nt-tunnel 2>&1 | grep -oE 'https://[a-z0-9-]+\.trycloudflare\.com' | head -n1
```

---

## Deploy na Oracle Cloud Always Free (OCI — VM `E2.1.Micro` 1 GB RAM ou `Ampere A1`)

O projeto vem pronto para produção 24/7 na VM **Always Free de 1 GB de RAM** (consumo real medido: **~196 MiB de RAM** total e **380 MB de disco**), com:
- **OAuth 2.1 + PKCE nativo (RFC 9728 / 8414 / 7591):** compatível nativamente com o **Gemini Web**, com cadastro de usuários (`open`, `invite_only` ou `closed`), rotação de refresh token, auditoria de uso por usuário no PostgreSQL e gestão via [users-oci.sh](scripts/users-oci.sh) (mantendo `MCP_API_KEY` em paralelo para `Antigravity` / `Gemini CLI`).
- **Rate Limiting nativo** por IP (`RATE_LIMIT_PER_MINUTE=60`, resposta `429` imediata) + `ForwardedHeaders` + hardening no [Caddyfile](Caddyfile) (redação de tokens nos logs + TLS Let's Encrypt automático).
- **Imagens multi-arch (`amd64`/`arm64`) no GHCR** via [.github/workflows/docker-publish.yml](.github/workflows/docker-publish.yml) — a VM de 1 GB só baixa imagens prontas em ~15s, sem precisar compilar `.NET`.
- **Scripts prontos:** [setup-oci.sh](scripts/setup-oci.sh) (swap 2 GB, Docker, firewall 80/443, `.env` + DuckDNS cron), [deploy-oci.sh](scripts/deploy-oci.sh) e [backup-db.sh](scripts/backup-db.sh).

Veja o passo a passo completo (incluindo domínio gratuito **DuckDNS** e conexão no Gemini Web/CLI/Antigravity) em **[docs/DEPLOY_OCI.md](docs/DEPLOY_OCI.md)**.

---

## Configuração em Clientes MCP (Gemini CLI / Antigravity)

```json
{
  "mcpServers": {
    "biblical-exegesis": {
      "httpUrl": "https://seu-dominio.com/mcp",
      "headers": {
        "Authorization": "Bearer SEU_MCP_API_KEY"
      }
    }
  }
}
```
*(Para testes locais, use `"httpUrl": "http://localhost:8080/mcp"` sem `headers`.)*
