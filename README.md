# Biblical Exegesis MCP Server

![.NET 10 LTS](https://img.shields.io/badge/.NET-10%20LTS-512BD4?logo=dotnet)
![PostgreSQL 17](https://img.shields.io/badge/PostgreSQL-17%20(pg__trgm%20%2B%20unaccent)-4169E1?logo=postgresql&logoColor=white)
![MCP](https://img.shields.io/badge/MCP-13%20Tools%20%2B%205%20Prompts-0A7EA4)
![OAuth 2.1](https://img.shields.io/badge/Auth-OAuth%202.1%20%2B%20PKCE%20(Gemini%20Web)-2E7D32)
![Docker](https://img.shields.io/badge/Docker-Multi--Arch%20(amd64%2Farm64)-2496ED?logo=docker&logoColor=white)

Servidor **Model Context Protocol (MCP)** dedicado à **exegese acadêmica de toda a Bíblia (66 livros protocanônicos + 16 deuterocanônicos da LXX)** — integrando **Antigo Testamento Massorético (Hebraico e Aramaico Bíblico)**, **Septuaginta Grega (LXX)**, **Novo Testamento Grego (Família 35 + Textus Receptus, Bizantino, NA28 e SBL)**, **léxicos acadêmicos integrais**, **referências cruzadas ponderadas** e **enciclopédia de personagens/lugares**.

Construído em **C# / .NET 10 (LTS)** + **PostgreSQL 17**, 100% isolado via **Docker Compose**, com **OAuth 2.1 + PKCE nativo** (aceito oficialmente pelo **Gemini Web**) e otimizado para rodar localmente ou 24/7 na **Oracle Cloud Always Free (VM `E2.1.Micro` de 1 GB de RAM)**.

O objetivo do projeto é conectar clientes de IA (**Gemini Web**, **Antigravity**, **Gemini CLI**, IDEs MCP) a um motor lexicográfico, morfológico e de concordância determinístico — garantindo **zero alucinação** em definições, formas originais, códigos de Strong (`Hxxxx`/`Gxxxx`), raízes semíticas, morfologia (**OSHM/TEHMC** no AT e **Robinson** no NT) e variantes textuais.

---

## Acervo Acadêmico Ingerido

| Escopo | Textos Originais | Léxicos, Aparatos e Referências |
| :--- | :--- | :--- |
| **Antigo Testamento (39 livros)** | **Texto Massorético** (Códice de Leningrado / WLC + 1.309 leituras *Ketiv* materializadas + versificação BHS + Hebraico e Aramaico Bíblico com morfologia **OSHM/TEHMC**) | **Brown-Driver-Briggs (BDB)** integral (`12.297` verbetes), **Strong Hebraico/Aramaico** (`8.674`), raízes semíticas e códigos **TWOT** |
| **Septuaginta Grega (LXX)** | **LXX Grega de Brenton / *Codex Vaticanus*** (`28.280` versos: `22.365` protocanônicos + `5.915` deuterocanônicos) + mapeamento automático de versificação **TVTMS** (`Sl 23 ↔ LXX Sl 22`; `Jr 31 ↔ LXX Jr 38`) | Ponte lexical determinística para Strong Grego + equivalentes hebraicos do **Abbott-Smith** |
| **Novo Testamento (27 livros)** | **Família 35** *(padrão NT, `99,81%` alinhado)*, **Textus Receptus (TR)**, **Bizantino (Byz)**, **NA28** e **SBL** com morfologia de **Robinson** | **Strong Grego** (`5.624`), **TBESG** (`11.035`), **Abbott-Smith** (`5.896`, com sinônimos e equivalentes LXX) e **LSJ completo** (`10.957` verbetes) |
| **Conexões & Entidades** | Toda a Bíblia (66 livros) | **344.799 referências cruzadas** ranqueadas por relevância (*OpenBible / TSK*) e **4.288 pessoas/lugares** com genealogias e desambiguação de homônimos (*TIPNR*) |

---

## Guia de Uso — Como Perguntar nos Clientes de IA

Não é necessário memorizar nomes de ferramentas: basta perguntar em português natural que o cliente MCP escolhe a ferramenta adequada (e você pode especificar a tradição textual ou acionar um dos 5 roteiros exegéticos prontos).

### A. Análise de Versículos e Comparação Textual
- **Parsing palavra por palavra (`parse_verse`):**
  - *"Analise morfologicamente Gênesis 1:1–3 no Texto Massorético."*
  - *"Faça o parsing de Daniel 7:13 em aramaico bíblico, destacando os binyanim (Peal, etc.)."*
  - *"Analise João 1:1–5 na Família 35 e compare 1 João 5:7–8 entre Família 35, Textus Receptus, Bizantino e NA28."*
- **Septuaginta × Texto Massorético (`get_lxx_verse`):**
  - *"Compare Isaías 7:14 no Texto Massorético e na Septuaginta, mostrando a ponte lexical do Abbott-Smith."*
  - *"Mostre Salmos 23:1 e Jeremias 31:31 na LXX comparando com o hebraico."* *(ajuste automático de versificação via `TVTMS`)*
  - *"Mostre o texto grego de Sabedoria 2:12 na LXX."*
- **Diferenças entre edições em capítulos ou livros (`diff_editions`):**
  - *"Mostre todas as divergências entre Família 35 e Textus Receptus em 1 João 5."*
  - *"Compare Mateus 1 entre Família 35 e NA28."*
  - *"Compare Qere (TM) e Ketiv em Gênesis 27."*

### B. Léxicos e Descoberta de Palavras
- **Verbetes integrais por Strong (`lookup_strong`):**
  - *"Mostre o verbete completo (`full`) do BDB e Strong para `H2617` (חֶסֶד) e `H1254` (בָּרָא)."*
  - *"Dê o estudo completo de `G3056` (λόγος) com TBESG, Abbott-Smith (sinônimos e equivalentes LXX) e o LSJ integral."*
- **Busca sem vogais/acentos (`search_lemma`):**
  - *"Procure no léxico por `בראשית`, `חסד` ou `αγαπη`."*
  - *"Busque termos do AT para `covenant` (`testament="ot"`) ou do NT para `grace` (`testament="nt"`)."*

### C. Concordância, Busca Gramatical e Estatísticas
- **Concordância completa (`word_occurrences`):**
  - *"Liste todas as ocorrências de `H1254` (בָּרָא) em Gênesis com análise OSHM."*
  - *"Onde `G5485` (χάρις) aparece em Romanos na Família 35 ou no Textus Receptus?"*
- **Busca textual na Septuaginta (`search_lxx`):**
  - *"Busque `παρθενος` em Isaías na Septuaginta."*
  - *"Procure `σοφια` em toda a LXX incluindo os livros deuterocanônicos."*
- **Co-ocorrência temática (`search_cooccurrences`):**
  - *"Onde `G5485` (χάρις) e `G4102` (πίστις) aparecem juntas em Romanos?"*
  - *"Onde `H2617` (חֶסֶד) e `H0571` (אֶמֶת) ocorrem juntas (ou em uma janela de ±2 versículos) em Salmos?"*
- **Busca morfológica direta (`search_morphology`):**
  - *"Liste todos os verbos no imperativo aoristo passivo em Romanos."*
  - *"Mostre todas as ocorrências de `H7725` (שׁוּב) no binyan Hiphil em Isaías."*
  - *"Busque verbos `wayyiqtol` em Gênesis 1 ou particípios perfeitos passivos (`V-RPP`) em Efésios."*
- **Estatísticas lexicais e *Hapax Legomena* (`vocabulary_stats`):**
  - *"Quais são todos os hapax legomena do NT que aparecem em 1 Timóteo?"*
  - *"Liste os 20 lemas teológicos mais frequentes em João 1 (excluindo artigos e conjunções)."*

### D. Intertextualidade e Personagens / Lugares
- **Referências cruzadas ponderadas (`get_cross_references`):**
  - *"Quais passagens do Novo Testamento citam ou aludem a Isaías 53:5 ou Gênesis 1:1? Traga o texto grego."*
  - *"Liste as 15 principais referências cruzadas de Salmos 22:1."*
- **Pessoas, lugares e genealogias (`lookup_entity`):**
  - *"Diferencie todos os 'Tiagos' (ou 'Marias' / 'Herodes') citados no Novo Testamento."*
  - *"Mostre a genealogia completa de Arão (`H0175`), seus Strongs hebraico/grego e referências."*
  - *"Quais pessoas e lugares aparecem em Mateus 2:1?"*

### E. Roteiros Exegéticos Prontos (`get_study_template` + 5 MCP Prompts)
Para estudos estruturados que encadeiam múltiplas ferramentas em ordem rigorosa (inclusive no **Gemini Web**):
- **`exegese_pericope`:** *"Use o roteiro `exegese_pericope` do servidor em Isaías 7:14"* (ou *"em Romanos 8:28–30"*).
- **`estudo_palavra`:** *"Use o roteiro `estudo_palavra` do servidor em `H2617`"* (ou *"em `G5485`"*).
- **`aparato_critico`:** *"Use o roteiro `aparato_critico` em 1 João 5 (F35 vs TR e NA28)."*
- **`panorama_entidade`:** *"Use o roteiro `panorama_entidade` para Belém"* (ou *"para Tiago"*).
- **`preparo_expositivo`:** *"Use o roteiro `preparo_expositivo` em Efésios 2:1–10."*

> **Dicas de uso:**
> - **Padrões automáticos:** no NT o servidor usa **Família 35** por padrão e no AT o **Texto Massorético**; basta citar outra tradição (`TR`, `Byz`, `NA28`, `Ketiv`) quando quiser comparar.
> - **Verbetes completos:** peça `detail_level="full"` no `lookup_strong` quando quiser ler o BDB ou LSJ integral.

---

## Referência das 13 Ferramentas MCP (`/mcp`)

| Tool | Parâmetros Principais | Descrição |
| :--- | :--- | :--- |
| **`lookup_strong`** | `code`, `detail_level="standard"`, `lsj_offset=0`, `lsj_max_chars=12000` | Consulta `Hxxxx` (Strong Hebraico + raiz + TWOT + **BDB**) ou `Gxxxx` (TBESG + Strong + **Abbott-Smith** + **LSJ**). |
| **`search_lemma`** | `query`, `fuzzy=true`, `limit=15`, `testament="all"` | Busca em Hebraico/Aramaico (sem niqqud), Grego (sem acentos + `ς→σ`), transliteração e glosas EN com `pg_trgm`. |
| **`word_occurrences`** | `lemma_or_strong`, `edition=auto`, `book=null`, `limit=30`, `offset=0` | Concordância no AT (`mt`, `ketiv`, `all`) ou NT (`f35`, `tr`, `byz`, `na28`, `sbl`, `all`), com contexto e morfologia em PT. |
| **`parse_verse`** | `reference`, `edition=auto`, `include_variants=true` | Análise palavra por palavra para os **66 livros** (até 30 versos): **OSHM/TEHMC** + Qere/Ketiv/BHS no AT; **Robinson** + variantes **F35/TR/Byz/NA28** no NT. |
| **`diff_editions`** | `scope`, `edition_a=auto`, `edition_b=auto`, `ignore_orthography=true`, `limit=50`, `offset=0` | Compara livro, capítulo ou faixa entre quaisquer duas tradições (`f35`/`tr`/`byz`/`na28`/`sbl` ou `mt`/`ketiv`), listando só versos divergentes. |
| **`search_cooccurrences`** | `strong_codes`, `edition=auto`, `book=null`, `window_verses=0`, `limit=30`, `offset=0` | Encontra 2–3 Strongs ou lemas juntos no mesmo versículo (`0`) ou em janela de `±1..3` versículos. |
| **`search_morphology`** | `pattern`, `strong_or_lemma=null`, `book=null`, `edition=auto`, `limit=30`, `offset=0` | Busca por código Robinson/OSHM (`V-APM`, `HVhp`) ou descrição gramatical em PT/EN (`"imperativo aoristo passivo"`, `"hiphil perfeito"`, `"wayyiqtol"`). |
| **`vocabulary_stats`** | `scope`, `mode="top"`, `edition=auto`, `exclude_function_words=true`, `limit=30` | Densidade lexical, vocabulário mais frequente e **hapax legomena** (`hapax_testament` e `hapax_book`). |
| **`get_cross_references`** | `reference`, `min_votes=1`, `direction="all"`, `limit=20`, `include_original_text=true`, `edition=auto` | Referências cruzadas ranqueadas por votos (OpenBible/TSK), com filtro `ot_only`/`nt_only` e texto original (TM / F35 / TR). |
| **`lookup_entity`** | `query=null`, `category="all"`, `verse_reference=null`, `include_references=true`, `ref_limit=25` | Pessoas, lugares, genealogias e entidades (`TIPNR`) com desambiguação de homônimos, aliases PT→EN e consulta por versículo. |
| **`get_lxx_verse`** | `reference`, `compare_mt=true`, `include_lexicon_links=true` | Texto grego da Septuaginta (Brenton, Domínio Público) com ajuste `TVTMS`, paralelo com o TM e ponte lexical Abbott-Smith. |
| **`search_lxx`** | `query`, `book=null`, `include_deuterocanonical=false`, `limit=25`, `offset=0` | Busca grega sem acentos na Septuaginta (39 livros protocanônicos por padrão; opção de incluir os 16 livros deuterocanônicos). |
| **`get_study_template`** | `workflow="list"`, `target=null`, `edition=null`, `edition_b=null` | Entrega os 5 roteiros exegéticos passo a passo adaptados ao alvo (AT vs NT), compartilhados com os `[McpServerPrompt]` nativos (`prompts/list`). |

---

## Fontes de Dados Abertas e Atribuição (100% Comercial-Safe)

Todo o corpus (20 fontes versionadas em [datasets.json](src/BiblicalExegesisMcp.Etl/datasets.json), **100% livres de cláusulas `NC` ou `GPL`**) é ingerido via `COPY` binário em streaming:

| Escopo | Dataset | Volume Ingerido | Fonte / Licença |
| :---: | :--- | :---: | :--- |
| **AT** | **STEPBible `TAHOT`** (4 arquivos: Gen–Mal) | 306.943 tokens (39 livros, WLC/Leningrado + 1.309 *Ketiv* materializados) | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **AT** | **OpenScriptures `BrownDriverBriggs.xml` + `LexicalIndex.xml`** | 12.297 verbetes BDB completos + raízes + TWOT | [openscriptures/HebrewLexicon](https://github.com/openscriptures/HebrewLexicon) (Domínio Público / CC BY 4.0) |
| **AT** | **OpenScriptures `HebrewStrong.xml`** | 8.674 verbetes Strong Hebraico/Aramaico | [openscriptures/HebrewLexicon](https://github.com/openscriptures/HebrewLexicon) (Domínio Público / CC BY 4.0) |
| **AT** | **STEPBible `TBESH`** *(somente metadados CC BY 4.0)* | 11.682 códigos `dStrong`, glosas e transliterações | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **LXX** | **Septuaginta Grega de Brenton (`grcbrent`)** | 28.280 versos (22.365 protocanônicos + 5.915 deuterocanônicos) | [eBible.org (`grcbrent`)](https://ebible.org/grcbrent/) (Domínio Público) |
| **LXX** | **STEPBible `TVTMS`** (Versificação Standard ↔ LXX) | 4.232 deslocamentos mapeados | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **NT** | **Família 35 (`f35` — Padrão NT)** | 7.954 versos / 140.258 tokens (`99,81%` Strong/lema e `99,74%` morfologia) | [eBible.org (`grcf35`)](https://ebible.org/find/details.php?id=grcf35) |
| **NT** | **STEPBible `TAGNT`** (Mat–Jhn + Act–Rev) | 145.593 tokens (`TR`, `Byz`, `NA28`, `SBL`, `WH`, `Treg`, `Tyn`) | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **NT** | **STEPBible `TBESG` & `TFLSJ`** | 11.035 entradas TBESG + 10.957 verbetes LSJ | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |
| **NT** | **Abbott-Smith TEI XML** | 5.896 verbetes (acepções, sinônimos e equivalentes LXX) | [translatable-exegetical-tools/Abbott-Smith](https://github.com/translatable-exegetical-tools/Abbott-Smith) |
| **NT** | **Strong's Greek XML** | 5.624 verbetes originais de Strong | [morphgnt/strongs-dictionary-xml](https://github.com/morphgnt/strongs-dictionary-xml) |
| **AT+NT** | **OpenBible.info Cross-References** *(somente grafo + votos)* | 344.799 pares de referências cruzadas (TSK + votos) | [OpenBible.info](https://www.openbible.info/labs/cross-references/) (CC BY 4.0) |
| **AT+NT** | **STEPBible `TIPNR`** (Pessoas, Lugares, Genealogias) | 4.288 entidades desambiguadas + 32.072 vínculos versículo-entidade | [STEPBible/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data) (CC BY 4.0) |

> **Atribuição e Licenciamento:**
> - Dados lexicográficos, morfológicos, de entidades (`TIPNR`) e versificação (`TVTMS`) criados por **STEPBible.org** com base no trabalho da **Tyndale House, Cambridge** ([STEPBible.github.io/STEPBible-Data](https://STEPBible.github.io/STEPBible-Data), **CC BY 4.0**). Do `TBESH` utilizamos exclusivamente os campos CC BY 4.0, descartando definições de terceiros e usando o **BDB** completo da OpenScriptures.
> - Grafo de referências cruzadas fornecido por **OpenBible.info** ([openbible.info/labs/cross-references](https://www.openbible.info/labs/cross-references/), **CC BY 4.0**), sem inclusão de texto ESV.
> - Septuaginta Grega de Sir Lancelot C. L. Brenton (*Codex Vaticanus*, 1851) via **eBible.org** (**Domínio Público**).

---

## Arquitetura

```mermaid
flowchart LR
    Client["Clientes IA (Gemini Web / Antigravity / Gemini CLI)"] -->|"HTTPS /mcp + OAuth 2.1 + PKCE"| Proxy["Nginx ou Caddy 2 (TLS Auto — OCI)"]
    Proxy -->|"HTTP interno :8080"| Server["BiblicalExegesisMcp.Server (.NET 10 LTS)\nRateLimiter → OAuth 2.1 / API Key → 13 Tools + 5 Prompts"]
    Server -->|"Dapper + Npgsql"| DB[("PostgreSQL 17 (pg_trgm + unaccent)\n380 MB disco | 20 datasets + OAuth Audit")]
    ETL["BiblicalExegesisMcp.Etl (profile etl)"] -->|"Streaming Binary COPY"| DB
    Sources["STEPBible (TAHOT/TAGNT/TBESG/TBESH/TFLSJ/TIPNR/TVTMS) + OpenScriptures (BDB/Strong) + OpenBible + Abbott-Smith + eBible (F35/LXX)"] -->|"Download + Cache"| ETL
```

---

## Execução Local (Docker Compose — Zero Instalação no Host)

```bash
cp .env.example .env

# 1. Subir PostgreSQL 17
docker compose up -d db

# 2. Rodar ETL completo (20 datasets: AT TM + LXX + NT Grego + Cross-Refs + TIPNR)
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

---

## Deploy na Oracle Cloud Always Free (OCI — VM `E2.1.Micro` 1 GB RAM ou `Ampere A1`)

O servidor roda 24/7 com folga na VM **Always Free de 1 GB de RAM** (consumo real medido: **~196 MiB de RAM** total e **380 MB de disco**), oferecendo:
- **OAuth 2.1 + PKCE nativo (RFC 9728 / 8414 / 7591):** aceito diretamente pelo **Gemini Web**, com cadastro de usuários configurável (`open`, `invite_only` ou `closed`), tokens JWT de 1h + rotação de refresh token de 30d e auditoria por usuário no PostgreSQL.
- **Gestão de Usuários e Auditoria ([users-oci.sh](scripts/users-oci.sh)):**
  ```bash
  sudo ./scripts/users-oci.sh list                       # listar usuários cadastrados
  sudo ./scripts/users-oci.sh stats                      # chamadas por usuário (24h / 7d / total)
  sudo ./scripts/users-oci.sh recent 20                  # últimas ferramentas MCP chamadas
  sudo ./scripts/users-oci.sh disable email@exemplo.com  # bloquear conta e revogar tokens
  sudo ./scripts/users-oci.sh invite-create CODIGO 20    # criar convite (modo invite_only)
  ```
- **Rate Limiting nativo** por IP (`RATE_LIMIT_PER_MINUTE=60`, resposta `429` imediata) + `ForwardedHeaders` + suporte a **Nginx** existente ou **Caddy 2** em container ([Caddyfile](Caddyfile)).
- **Imagens multi-arch (`amd64`/`arm64`) no GHCR** via [.github/workflows/docker-publish.yml](.github/workflows/docker-publish.yml) + scripts [setup-oci.sh](scripts/setup-oci.sh), [deploy-oci.sh](scripts/deploy-oci.sh) e [backup-db.sh](scripts/backup-db.sh).

Veja o guia passo a passo completo (OCI + DuckDNS + Nginx/Caddy + OAuth) em **[docs/DEPLOY_OCI.md](docs/DEPLOY_OCI.md)**.

---

## Conexão nos Clientes MCP

### Gemini Web (OAuth 2.1 + PKCE)
Adicione a URL `https://seu-dominio.duckdns.org/mcp` — o Gemini detecta os metadados OAuth automaticamente, abre a tela de **Entrar / Criar Conta** do seu servidor e conclui a vinculação.

### Antigravity (`~/.gemini/config/mcp_config.json`)
```json
{
  "mcpServers": {
    "biblical-exegesis": {
      "url": "https://seu-dominio.duckdns.org/mcp",
      "headers": {
        "Authorization": "Bearer SUA_MCP_API_KEY"
      }
    }
  }
}
```

### Gemini CLI
```json
{
  "mcpServers": {
    "biblical-exegesis": {
      "httpUrl": "https://seu-dominio.duckdns.org/mcp",
      "headers": {
        "Authorization": "Bearer SUA_MCP_API_KEY"
      }
    }
  }
}
```
*(Para desenvolvimento local sem autenticação, use `http://localhost:8080/mcp` sem `headers`.)*

---

## Documentação Completa de Engenharia

Para especificações aprofundadas, acesse a **[Central de Documentação (`docs/INDEX.md`)](docs/INDEX.md)**:

- **Produto & Requisitos:** [Catálogo Resumido de Features](docs/product/FEATURES_OVERVIEW.md) · [Especificação Detalhada das 13 Tools e 5 Workflows](docs/product/FEATURES_DETAILED.md) · [Requisitos e 14 Casos de Uso](docs/product/REQUIREMENTS_AND_USE_CASES.md)
- **Arquitetura & Dados:** [Arquitetura (C4 + Fluxos)](docs/architecture/ARCHITECTURE.md) · [Modelo de Dados (21 Tabelas)](docs/architecture/DATA_MODEL.md) · [Pipeline ETL & Licenças](docs/architecture/ETL_AND_DATASETS.md) · [ADRs (Decisões Técnicas)](docs/architecture/adr/README.md)
- **Contratos, Segurança & Operação:** [Referência MCP & HTTP](docs/technical/MCP_AND_HTTP_REFERENCE.md) · [Segurança & OAuth 2.1](docs/technical/SECURITY_AND_OAUTH.md) · [Estratégia de Testes](docs/technical/TESTING_STRATEGY.md) · [Runbook Operacional](docs/operations/OPERATIONS_RUNBOOK.md)
- **Governança:** [CHANGELOG.md](CHANGELOG.md) · [CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md) · [LICENSE](LICENSE)
