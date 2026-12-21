# Requisitos de Software e Casos de Uso (SRS)

Este documento especifica os **Requisitos Funcionais (RF)**, **Requisitos Não-Funcionais (RNF)**, **Personas** e os **14 Casos de Uso Formais (`UC-01` a `UC-14`)** do **Biblical Exegesis MCP Server (`v2.4.0`)**, seguindo os princípios das normas **IEEE 830 / ISO 29148**.

---

## 1. Visão do Produto e Fronteira de Responsabilidade

Modelos de Linguagem (LLMs) generalistas frequentemente alucinam códigos Strong, formas morfológicas (Robinson/OSHM), variantes textuais e definições lexicográficas ao tentar responder "de memória".

O **Biblical Exegesis MCP Server** atua como **fonte determinística de verdade** conectada via **Model Context Protocol (MCP)**:
- **Responsabilidade do Servidor MCP (Determinístico):** consultar o banco PostgreSQL 17 ingerido de 20 datasets acadêmicos abertos e retornar texto original, códigos Strong, morfologia decodificada, variantes, verbetes integrais, estatísticas, referências cruzadas e genealogias com **zero alucinação**.
- **Responsabilidade do Cliente IA (Gemini Web, Antigravity, Gemini CLI):** interpretar a pergunta do usuário em linguagem natural, orquestrar uma ou mais ferramentas MCP e sintetizar a resposta pedagógica ou homilética estritamente sobre os fatos devolvidos pelo servidor.

---

## 2. Personas (Atores do Sistema)

| Ator | Perfil | Objetivo Principal | Cliente Típico |
| :--- | :--- | :--- | :--- |
| **Estudante de Teologia** | Graduação/seminário em Hebraico, Grego e Exegese | Conferir parsing palavra por palavra, consultar léxicos (BDB, Abbott-Smith, LSJ) e aprender morfologia sem erros | Gemini Web (OAuth 2.1) |
| **Pastor / Expositor Bíblico** | Preparo semanal de sermões e estudos bíblicos | Estruturar exegese de perícopes, rastrear referências cruzadas, distinguir personagens homônimos e preparar esboços expositivos | Gemini Web / Antigravity |
| **Pesquisador / Crítico Textual** | Estudos avançados de tradição textual e linguística | Comparar Família 35, TR, Bizantino, NA28, SBL, Ketiv/Qere e Septuaginta; buscar padrões morfológicos e *hapax legomena* | Antigravity / Gemini CLI |
| **Administrador OCI / DevOps** | Operador da instância na Oracle Cloud Always Free | Provisionar VM, rodar ETL, gerenciar usuários/convites OAuth, auditar uso e manter backups | SSH + `scripts/*.sh` |

---

## 3. Requisitos Funcionais (RF)

| ID | Requisito Funcional | Componente / Tool |
| :--- | :--- | :--- |
| **RF-01** | Consultar verbetes lexicográficos completos por código Strong Grego (`Gxxxx`) ou Hebraico/Aramaico (`Hxxxx`), com níveis `brief`, `standard` e `full` paginado (BDB e LSJ). | `lookup_strong` |
| **RF-02** | Buscar lemas em Grego (sem acentos, normalizando `ς→σ`), Hebraico/Aramaico (sem *niqqud*/cantilação), transliteração ASCII ou glosa em inglês, com suporte a busca aproximada (`pg_trgm`) e filtro por testamento. | `search_lemma` |
| **RF-03** | Listar concordância completa de um código Strong ou lema no AT ou NT com contexto textual (forma destacada em negrito), morfologia decodificada em português, filtro por livro/edição e paginação. | `word_occurrences` |
| **RF-04** | Executar análise palavra por palavra (*parsing*) de versículo ou faixa (até 30 versos) nos 66 livros protocanônicos, usando **Texto Massorético** (padrão AT) e **Família 35** (padrão NT), com notas de variantes textuais e Qere/Ketiv. | `parse_verse` |
| **RF-05** | Comparar duas tradições textuais em um livro, capítulo ou faixa (`f35`, `tr`, `byz`, `na28`, `sbl` no NT; `mt`, `ketiv` no AT), exibindo somente versículos divergentes e permitindo ignorar diferenças puramente ortográficas. | `diff_editions` |
| **RF-06** | Encontrar passagens onde 2 ou 3 códigos Strong/lemas co-ocorrem no mesmo versículo (`window_verses=0`) ou em janela de `±1..3` versículos no mesmo capítulo. | `search_cooccurrences` |
| **RF-07** | Pesquisar ocorrências por padrão morfológico usando códigos Robinson/OSHM ou descrições gramaticais em português/inglês (ex.: `"imperativo aoristo passivo"`, `"hiphil perfeito"`, `"wayyiqtol"`). | `search_morphology` |
| **RF-08** | Calcular estatísticas lexicais de um livro ou capítulo: total de palavras, densidade lexical, termos mais frequentes (excluindo ou não palavras funcionais) e *hapax legomena* (do testamento ou do livro). | `vocabulary_stats` |
| **RF-09** | Consultar referências cruzadas ponderadas por votos comunitários (OpenBible/TSK) para até 5 versículos, com filtro de direção (`all`, `ot_only`, `nt_only`) e inclusão opcional do texto original. | `get_cross_references` |
| **RF-10** | Consultar pessoas, lugares, povos e genealogias (TIPNR) com desambiguação de homônimos, aliases português→inglês, busca por Strong/forma original e listagem de todas as entidades citadas em um versículo. | `lookup_entity` |
| **RF-11** | Retornar o texto grego da Septuaginta (Brenton / *Codex Vaticanus*) para livros protocanônicos e deuterocanônicos, com ajuste automático de versificação (`TVTMS`), paralelo opcional com o TM e ponte lexical Abbott-Smith. | `get_lxx_verse` |
| **RF-12** | Pesquisar termos ou frases gregas sem acentos na Septuaginta, com filtro de livro e opção de incluir os 16 livros deuterocanônicos. | `search_lxx` |
| **RF-13** | Expor 5 roteiros exegéticos estruturados tanto como `[McpServerPrompt]` nativos (`prompts/list`) quanto via ferramenta `get_study_template` (para clientes que consomem apenas Tools, como Gemini Web). | `ExegesisPrompts` + `get_study_template` |
| **RF-14** | Aceitar referências bíblicas e nomes de livros em português e inglês (com ou sem acentos/abreviações) para os 66 livros protocanônicos + 16 deuterocanônicos da LXX. | `BibleBookCatalog` + `ReferenceParser` |
| **RF-15** | Prover autenticação **OAuth 2.1 + PKCE (`S256`)** compatível com Gemini Web (RFC 9728, RFC 8414, RFC 7591), com cadastro configurável (`open`, `invite_only`, `closed`), login, emissão de JWT, rotação de refresh token e revogação. | `OAuthEndpoints` + `OAuthCrypto` |
| **RF-16** | Suportar autenticação híbrida com `MCP_API_KEY` estático para clientes CLI/IDE (Antigravity, Gemini CLI) e modo aberto em desenvolvimento local. | `ApiKeyAuthMiddleware` |
| **RF-17** | Registrar auditoria assíncrona de chamadas MCP por usuário/ator (`oauth_usage_logs`) e disponibilizar CLI administrativa para gestão de contas, estatísticas e convites. | `OAuthRepository` + `scripts/users-oci.sh` |
| **RF-18** | Expor endpoints de saúde (`/health/live` para probes Docker e `/health` com contagens dos 20 datasets ingeridos). | `Program.cs` |

---

## 4. Requisitos Não-Funcionais (RNF)

| ID | Categoria | Requisito Não-Funcional | Critério Mensurável |
| :--- | :--- | :--- | :--- |
| **RNF-01** | **Determinismo** | Zero preenchimento especulativo em léxicos, morfologia ou alinhamento textual. | Alinhamento F35 conservador (`99,81%` Strong/lema; `273` variantes sem chute explícitas como `untagged_f35_variant`). |
| **RNF-02** | **Eficiência de Memória** | Operar 24/7 na VM gratuita Oracle Cloud (`VM.Standard.E2.1.Micro`, 1 GB RAM). | Consumo total em produção ≤ `250 MiB` RAM (medido: `~196 MiB` com Caddy ou `~178 MiB` com Nginx no host). |
| **RNF-03** | **Eficiência de Armazenamento** | Banco completo (20 datasets + índices + OAuth) compacto para disco/backup rápido. | Ocupação total ≤ `500 MB` em disco (medido: `~380 MB`). |
| **RNF-04** | **Isolamento e Portabilidade** | Zero dependências instaladas no host; suporte a servidores `x86_64` e ARM (`Ampere A1`). | 100% Docker Compose + imagens multi-arch (`linux/amd64`, `linux/arm64`) publicadas no GHCR. |
| **RNF-05** | **Licenciamento Comercial** | Todo o corpus deve permitir uso comercial e hospedagem em servidor de IA sem copyleft viral. | 0 datasets sob licença `NC`, `ND` ou `GPL` (100% CC BY 4.0 / Domínio Público). |
| **RNF-06** | **Segurança** | Proteção contra força bruta, CSRF, SQL Injection, vazamento de senhas e abuso de API. | `PBKDF2-SHA256` (100k), PKCE `S256`, rate limiting `QueueLimit=0` (`HTTP 429`), Dapper parametrizado, revogação efetiva em ≤ `60s`. |
| **RNF-07** | **Resiliência de Dados** | Recargas completas do ETL nunca podem apagar contas de usuários, convites ou logs. | Tabelas `oauth_*` (migração `005`) criadas idempotentemente e isoladas do `TRUNCATE` do ETL. |
| **RNF-08** | **Confiabilidade do ETL** | Ingestão completa concluível mesmo em CPU compartilhada (`1/8 OCPU` na OCI). | Streaming `COPY` binário com `CommandTimeout=600s`, `KeepAlive=30s`, `synchronous_commit=off` (~`340s` na E2.1.Micro). |
| **RNF-09** | **Testabilidade** | Cobertura automatizada de regras de domínio, parsers, SQL, prompts e criptografia OAuth. | `94` testes xUnit passando em container isolado (`Dockerfile.test`) com `0` erros e `0` warnings. |
| **RNF-10** | **Escalabilidade Stateless** | O endpoint `/mcp` não depende de sessão em memória RAM no servidor. | Transporte MCP HTTP configurado com `Stateless = true`; autenticação via JWT stateless + cache leve de 60s. |

---

## 5. Diagrama de Casos de Uso

```mermaid
flowchart LR
    Student(["Estudante de Teologia"])
    Pastor(["Pastor / Expositor"])
    Scholar(["Pesquisador / Crítico Textual"])
    Admin(["Administrador OCI"])

    subgraph MCP["Biblical Exegesis MCP Server"]
        UC01["UC-01: Consultar Léxico por Strong"]
        UC02["UC-02: Buscar Lema (Grego/Hebraico/Glosa)"]
        UC03["UC-03: Analisar Versículo (Parsing)"]
        UC04["UC-04: Comparar Edições Textuais"]
        UC05["UC-05: Concordância por Termo"]
        UC06["UC-06: Co-ocorrência Temática"]
        UC07["UC-07: Busca Morfológica Direta"]
        UC08["UC-08: Estatísticas e Hapax Legomena"]
        UC09["UC-09: Referências Cruzadas"]
        UC10["UC-10: Entidades e Genealogias"]
        UC11["UC-11: Comparar e Buscar na LXX"]
        UC12["UC-12: Executar Roteiros Exegéticos"]
        UC13["UC-13: Vincular Gemini Web (OAuth 2.1)"]
        UC14["UC-14: Gerir Usuários, Auditoria e Backup"]
    end

    Student --> UC01
    Student --> UC02
    Student --> UC03
    Student --> UC10
    Student --> UC13

    Pastor --> UC03
    Pastor --> UC05
    Pastor --> UC06
    Pastor --> UC09
    Pastor --> UC12
    Pastor --> UC13

    Scholar --> UC04
    Scholar --> UC07
    Scholar --> UC08
    Scholar --> UC11
    Scholar --> UC12

    Admin --> UC14
```

---

## 6. Especificação Detalhada dos Casos de Uso (`UC-01` a `UC-14`)

### `UC-01` — Consultar Léxico Completo por Código Strong
- **Atores:** Estudante de Teologia, Pastor, Pesquisador (via Cliente IA).
- **Ferramenta:** `lookup_strong`.
- **Pré-condições:** Usuário conhece o código Strong (`G3056`, `H2617`) ou o obteve via `UC-02` / `UC-03`.
- **Fluxo Principal:**
  1. Usuário solicita a definição de um código Strong (ex.: *"Mostre o verbete completo do BDB para H2617"*).
  2. Cliente IA invoca `lookup_strong(code="H2617", detail_level="full")`.
  3. Servidor normaliza o código (`StrongCodeNormalizer`), consulta `lexicon_entries` e as tabelas especializadas (`lexicon_bdb` para AT; `lexicon_abbott_smith` + `lexicon_lsj` para NT).
  4. Servidor formata e devolve Markdown com lema, transliteração, etimologia/raiz, frequências canônicas e verbetes acadêmicos.
- **Fluxos Alternativos:**
  - *A1 (Verbete extenso):* Quando BDB/LSJ excede `lsj_max_chars` (padrão `12000`), o servidor sinaliza o total de caracteres e o cliente solicita a próxima página com `lsj_offset`.
  - *A2 (Modo rápido):* Com `detail_level="brief"`, retorna apenas glosa, lema, etimologia e contagens.
- **Fluxos de Exceção:** Código inválido ou inexistente retorna orientação determinística sugerindo `search_lemma`.
- **Pós-condições:** Usuário recebe definições lexicográficas literais sem síntese inventada.

### `UC-02` — Descobrir Lemas sem Vogais/Acentos ou por Glosa
- **Atores:** Estudante de Teologia, Pastor, Pesquisador.
- **Ferramenta:** `search_lemma`.
- **Pré-condições:** Usuário possui uma palavra em grego/hebraico (com ou sem sinais diacríticos), transliteração ou significado em inglês.
- **Fluxo Principal:**
  1. Usuário pergunta (ex.: *"Procure no léxico por `חסד` ou termos do AT para `covenant`"*).
  2. Cliente IA chama `search_lemma(query, fuzzy=true, limit=15, testament="ot")`.
  3. Servidor detecta o alfabeto, remove acentos/niqqud (`GreekNormalizer` / `HebrewNormalizer`) e executa busca exata + trigramas `pg_trgm` em `lexicon_entries`.
  4. Retorna lista ranqueada com códigos Strong, lemas, transliterações, glosas e frequências.
- **Fluxos Alternativos:** `fuzzy=false` restringe a correspondências exatas ou por prefixo; `testament="all"` busca nos dois testamentos simultaneamente.
- **Fluxos de Exceção:** `query` vazia retorna instrução de uso; ausência de hits retorna lista vazia clara sem inventar termos.
- **Pós-condições:** Usuário obtém códigos Strong exatos para encadear com `UC-01` ou `UC-05`.

### `UC-03` — Analisar Morfologicamente Versículo ou Perícope (*Parsing*)
- **Atores:** Estudante de Teologia, Pastor, Pesquisador.
- **Ferramenta:** `parse_verse`.
- **Pré-condições:** Referência pertence aos 66 livros protocanônicos (até 30 versículos por chamada).
- **Fluxo Principal:**
  1. Usuário solicita parsing (ex.: *"Analise morfologicamente Gênesis 1:1–3"* ou *"Analise João 1:1–5 na Família 35"*).
  2. `ReferenceParser` resolve abreviações em PT/EN e valida o intervalo.
  3. Servidor resolve a edição automática (`mt` no AT, `f35` no NT) ou usa a edição solicitada.
  4. Consulta `ot_tokens` (AT) ou `f35_tokens`/`nt_tokens` (NT), decodifica morfologia via `OshmMorphDecoder` ou `RobinsonMorphDecoder` para português e anexa notas de variantes (`include_variants=true`).
  5. Retorna texto original completo + tabela palavra por palavra.
- **Fluxos Alternativos:**
  - *A1 (Aramaico Bíblico):* Em passagens como `Dn 7:13`, o decodificador OSHM identifica `language=arc` e decodifica *binyanim* aramaicos (Peal, Pael, Haphel, etc.).
  - *A2 (Edição alternativa):* Usuário pede `edition="tr"`, `na28`, `sbl`, `byz` ou `ketiv`.
- **Fluxos de Exceção:** Intervalo > 30 versos ou referência malformada retorna mensagem de validação clara.
- **Pós-condições:** Cada palavra do versículo tem lema, Strong e morfologia verificados.

### `UC-04` — Comparar Variantes entre Edições Textuais
- **Atores:** Pesquisador, Estudante de Teologia, Pastor.
- **Ferramenta:** `diff_editions`.
- **Pré-condições:** Escopo válido (livro inteiro, capítulo ou faixa) e duas edições distintas do mesmo testamento.
- **Fluxo Principal:**
  1. Usuário solicita comparação (ex.: *"Mostre todas as divergências entre Família 35 e Textus Receptus em 1 João 5"* ou *"Compare Qere e Ketiv em Gênesis 27"*).
  2. Servidor carrega os versículos de `edition_a` e `edition_b` no escopo.
  3. Aplica normalização ortográfica quando `ignore_orthography=true` (ignorando acentos, pontuação e nu móvel) para filtrar apenas variantes textuais reais.
  4. Retorna relatório paginado contendo exclusivamente os versículos com divergência e o resumo estatístico.
- **Fluxos Alternativos:** `ignore_orthography=false` exibe também variações de ortografia/pontuação.
- **Fluxos de Exceção:** Se `edition_a == edition_b`, retorna erro orientando a escolha de duas edições distintas.
- **Pós-condições:** Usuário identifica rapidamente todas as variantes relevantes sem inspeção manual verso a verso.

### `UC-05` — Levantar Concordância Exata de um Termo
- **Atores:** Pastor, Estudante de Teologia, Pesquisador.
- **Ferramenta:** `word_occurrences`.
- **Pré-condições:** Código Strong (`Gxxxx`/`Hxxxx`) ou lema grego/hebraico informado.
- **Fluxo Principal:**
  1. Usuário pergunta (ex.: *"Onde G5485 aparece em Romanos na Família 35?"*).
  2. Servidor filtra `f35_tokens`, `nt_tokens` ou `ot_tokens` pelo termo, livro e edição, contando o total de ocorrências.
  3. Reconstrói o texto original de cada versículo com a palavra-alvo em **negrito** e decodifica a morfologia da ocorrência específica.
  4. Retorna página de resultados (`limit`/`offset`) com totalizador.
- **Fluxos Alternativos:** `edition="all"` inclui ocorrências variantes de múltiplas tradições; `book=null` consulta todo o testamento.
- **Fluxos de Exceção:** Livro não reconhecido ou mistura de Strong AT com edição NT retorna erro de parâmetro explícito.
- **Pós-condições:** Concordância fiel e completa com contexto morfológico.

### `UC-06` — Rastrear Co-ocorrência Temática (2–3 Termos)
- **Atores:** Pastor, Pesquisador.
- **Ferramenta:** `search_cooccurrences`.
- **Pré-condições:** 2 ou 3 códigos Strong ou lemas separados por vírgula/ponto-e-vírgula/`+`.
- **Fluxo Principal:**
  1. Usuário solicita interseção temática (ex.: *"Onde `H2617` e `H0571` aparecem juntos numa janela de ±2 versículos em Salmos?"*).
  2. Servidor resolve os códigos/lemas e consulta versículos (ou janelas `±1..3` no mesmo capítulo) onde todos os termos co-ocorrem.
  3. Retorna passagens com todos os termos-alvo destacados em negrito e total de correspondências.
- **Fluxos Alternativos:** `window_verses=0` (padrão) exige co-ocorrência estrita no mesmo versículo.
- **Fluxos de Exceção:** Menos de 2 ou mais de 3 termos, ou termos de testamentos incompatíveis, retornam mensagem de erro orientativa.
- **Pós-condições:** Mapeamento exato das passagens onde temas teológicos convergem.

### `UC-07` — Executar Busca Morfológica Direta
- **Atores:** Pesquisador, Estudante de Teologia.
- **Ferramenta:** `search_morphology`.
- **Pré-condições:** Padrão morfológico (código Robinson/OSHM ou descrição em PT/EN).
- **Fluxo Principal:**
  1. Usuário pede construção sintática (ex.: *"Liste todos os verbos no imperativo aoristo passivo em Romanos"* ou *"Mostre H7725 no binyan Hiphil em Isaías"*).
  2. `MorphPatternTranslator` converte descrições em PT/EN para padrões regex/SQL sobre `morph_code` (Robinson ou OSHM).
  3. Servidor executa consulta indexada opcionalmente combinada com `strong_or_lemma` e `book`.
  4. Retorna ocorrências com forma flexionada, código morfológico e decodificação em português.
- **Fluxos Alternativos:** Aceita diretamente códigos técnicos (`V-APM`, `V-RPP`, `HVhp`, `Vqw`).
- **Fluxos de Exceção:** Padrão vazio ou não traduzível retorna erro explicando formatos aceitos.
- **Pós-condições:** Lista exaustiva de ocorrências gramaticais sem varredura manual.

### `UC-08` — Calcular Estatísticas Lexicais e *Hapax Legomena*
- **Atores:** Pesquisador, Pastor, Estudante de Teologia.
- **Ferramenta:** `vocabulary_stats`.
- **Pré-condições:** Escopo de livro ou capítulo válido.
- **Fluxo Principal:**
  1. Usuário solicita perfil lexical (ex.: *"Quais são os hapax legomena do NT em 1 Timóteo?"* ou *"Liste os 20 lemas mais frequentes em João 1"*).
  2. Servidor calcula total de tokens, lemas distintos e razão de densidade lexical (TTR).
  3. Conforme `mode` (`top`, `hapax_testament`, `hapax_book`), agrega lemas com glosas e contagens (filtrando palavras funcionais por padrão em `top`).
  4. Retorna tabela estatística formatada em Markdown.
- **Fluxos Alternativos:** `exclude_function_words=false` inclui artigos, preposições e conjunções no ranking `top`.
- **Fluxos de Exceção:** Escopo inválido ou `mode` desconhecido retorna erro de parâmetro.
- **Pós-condições:** Raio-X quantitativo do vocabulário do texto.

### `UC-09` — Explorar Referências Cruzadas Ponderadas (AT ↔ NT)
- **Atores:** Pastor, Estudante de Teologia, Pesquisador.
- **Ferramenta:** `get_cross_references`.
- **Pré-condições:** Referência válida de 1 a 5 versículos.
- **Fluxo Principal:**
  1. Usuário pergunta (ex.: *"Quais passagens do NT citam ou aludem a Isaías 53:5? Traga o texto grego"*).
  2. Servidor consulta `cross_references` filtrando por `min_votes` e `direction` (`nt_only`), ordenando por `votes DESC`.
  3. Quando `include_original_text=true`, enriquece cada destino com o texto original do TM (AT) ou da Família 35/edição escolhida (NT).
  4. Retorna lista ranqueada de conexões bíblicas.
- **Fluxos Alternativos:** `min_votes=10+` isola citações principais; `include_original_text=false` entrega lista compacta ultrarrápida.
- **Fluxos de Exceção:** Mais de 5 versículos na consulta retorna aviso solicitando reduzir a faixa.
- **Pós-condições:** Rede intertextual canônica priorizada por relevância.

### `UC-10` — Desambiguar Personagens, Lugares e Genealogias
- **Atores:** Estudante de Teologia, Pastor, Pesquisador.
- **Ferramenta:** `lookup_entity`.
- **Pré-condições:** Nome (PT/EN), Strong, forma original OU `verse_reference`.
- **Fluxo Principal:**
  1. Usuário pergunta (ex.: *"Diferencie todos os 'Tiagos' do NT"* ou *"Mostre a genealogia de Arão"* ou *"Quais entidades aparecem em Mateus 2:1?"*).
  2. Servidor traduz aliases PT→EN via `PortugueseEntityAliases` (quando aplicável) e consulta `biblical_entities` + `entity_references`.
  3. Retorna cada entidade desambiguada com nome único TIPNR, categoria (`PERSON`/`PLACE`/`OTHER`), família (pais, irmãos, cônjuges, filhos), Strongs, formas originais, biografia e referências.
- **Fluxos Alternativos:** Modo `verse_reference` lista todas as pessoas e lugares citados no versículo informado; filtro `category` restringe a `PERSON`, `PLACE` ou `OTHER`.
- **Fluxos de Exceção:** Nem `query` nem `verse_reference` informados retorna erro orientativo.
- **Pós-condições:** Eliminação de confusões entre homônimos bíblicos.

### `UC-11` — Comparar TM × Septuaginta e Buscar na LXX
- **Atores:** Pesquisador, Estudante de Teologia, Pastor.
- **Ferramentas:** `get_lxx_verse`, `search_lxx`.
- **Pré-condições:** Referência pertencente ao AT ou aos 16 livros deuterocanônicos da LXX (para `get_lxx_verse`) ou expressão grega (para `search_lxx`).
- **Fluxo Principal:**
  1. Usuário solicita comparação (ex.: *"Compare Salmos 23:1 no TM e na Septuaginta"* ou *"Busque `παρθενος` em Isaías na LXX"*).
  2. Em `get_lxx_verse`, o servidor consulta `versification_map` (`TVTMS`) para ajustar automaticamente deslocamentos (ex.: `Sl 23:1 TM → Sl 22:1 LXX`), busca `lxx_verses`, anexa `ot_tokens` (`compare_mt=true`) e cruza palavras gregas com equivalentes hebraicos do `lexicon_abbott_smith` (`include_lexicon_links=true`).
  3. Em `search_lxx`, normaliza o grego sem acentos e pesquisa via `GIN pg_trgm` em `lxx_verses`, anotando a referência paralela TM quando divergente.
- **Fluxos Alternativos:** Em `search_lxx`, `include_deuterocanonical=true` inclui os 16 livros deuterocanônicos da LXX; em `get_lxx_verse`, livros deuterocanônicos (ex.: `Sabedoria 2:12`) retornam somente LXX sem paralelo TM.
- **Fluxos de Exceção:** Referência do NT enviada a `get_lxx_verse` ou `search_lxx` retorna orientação indicando `parse_verse`.
- **Pós-condições:** Ponte precisa entre hebraico do AT e grego koiné da LXX/NT.

### `UC-12` — Executar Roteiro Exegético Guiado
- **Atores:** Pastor, Estudante de Teologia, Pesquisador.
- **Ferramentas/Prompts:** `get_study_template` e `[McpServerPrompt]` (`exegese_pericope`, `estudo_palavra`, `aparato_critico`, `panorama_entidade`, `preparo_expositivo`).
- **Pré-condições:** Cliente IA conectado ao servidor MCP.
- **Fluxo Principal:**
  1. Usuário aciona um prompt nativo ou pede em linguagem natural (ex.: *"Use o roteiro `exegese_pericope` em Isaías 7:14"*).
  2. Servidor detecta automaticamente se o alvo é AT ou NT via `StudyTemplates` e devolve um plano metodológico passo a passo indicando a sequência exata de tools MCP a chamar.
  3. Cliente IA executa as tools em ordem e entrega o estudo exegético consolidado com base exclusivamente nos dados retornados.
- **Fluxos Alternativos:** `workflow="list"` lista todos os 5 roteiros disponíveis e exemplos de uso.
- **Fluxos de Exceção:** Workflow desconhecido retorna o catálogo de opções válidas.
- **Pós-condições:** Estudo completo seguindo metodologia histórico-gramatical consistente.

### `UC-13` — Vincular Cliente Gemini Web via OAuth 2.1 + PKCE
- **Atores:** Estudante de Teologia, Pastor, Pesquisador.
- **Endpoints:** `/.well-known/*`, `/oauth/register`, `/oauth/authorize`, `/oauth/token`, `/mcp`.
- **Pré-condições:** Servidor em produção HTTPS com `OAUTH_ENABLED=true`.
- **Fluxo Principal:**
  1. Usuário adiciona a URL `https://<dominio>/mcp` como app personalizado no Gemini Web.
  2. Gemini recebe `401` com `WWW-Authenticate` (RFC 9728), consulta `/.well-known/oauth-protected-resource/mcp` e `/.well-known/oauth-authorization-server`.
  3. Gemini registra-se dinamicamente via `POST /oauth/register` (RFC 7591) e redireciona o navegador para `GET /oauth/authorize` com `code_challenge` (`S256`).
  4. Usuário entra com conta existente ou cria conta na tela HTML (respeitando `OAUTH_REGISTRATION_MODE`).
  5. Servidor valida CSRF HMAC, emite `authorization_code` de uso único e redireciona de volta ao Gemini.
  6. Gemini troca o código + `code_verifier` em `POST /oauth/token` e recebe JWT Access Token (1h) + Refresh Token rotativo (30d).
- **Fluxos Alternativos:** Em modo `invite_only`, o usuário informa o código de convite no cadastro; na renovação após 1h, o Gemini usa `grant_type=refresh_token`.
- **Fluxos de Exceção:** Código PKCE inválido, CSRF expirado, convite esgotado ou cadastro `closed` bloqueiam o fluxo com erro OAuth padrão (`invalid_grant`, `access_denied`).
- **Pós-condições:** Conta vinculada ao Gemini Web e todas as chamadas autenticadas e auditadas por usuário.

### `UC-14` — Gerenciar Usuários, Auditoria e Backups na OCI
- **Atores:** Administrador OCI.
- **Ferramentas:** `scripts/users-oci.sh`, `scripts/backup-db.sh`, `scripts/deploy-oci.sh`.
- **Pré-condições:** Acesso SSH à VM OCI com containers `db` e `mcp-server` saudáveis.
- **Fluxo Principal:**
  1. Administrador lista contas (`./scripts/users-oci.sh list`), verifica ranking de chamadas (`stats`) ou histórico recente (`recent 30`).
  2. Para criar convite ou revogar abuso, executa `invite-create` ou `disable email@dominio.com`.
  3. Periodicamente gera backup compactado com `./scripts/backup-db.sh` (rotação automática de 7 arquivos com `chmod 600`).
- **Fluxos Alternativos:** Reativar conta com `enable <email>`; atualizar servidor sem perder usuários com `./scripts/deploy-oci.sh`.
- **Fluxos de Exceção:** Container `db` parado aborta o comando com `set -euo pipefail` sem corromper dados.
- **Pós-condições:** Operação controlada, auditável e recuperável.
