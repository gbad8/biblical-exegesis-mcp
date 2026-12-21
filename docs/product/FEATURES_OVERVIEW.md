# Catálogo Resumido de Features

Visão executiva e estruturada de todas as capacidades do **Biblical Exegesis MCP Server (`v2.4.0`)**. Para parâmetros completos, regras internas, casos de borda e exemplos detalhados, consulte [`FEATURES_DETAILED.md`](FEATURES_DETAILED.md).

---

## 1. Macro-Domínios Funcionais

O sistema é organizado em **6 domínios complementares**:

1. **Léxicos Acadêmicos Integrais:** consulta determinística a Strong's (AT/NT), TBESG, TBESH, Brown-Driver-Briggs (BDB), Abbott-Smith e Liddell-Scott-Jones (LSJ) com busca sem diacríticos e fuzzy.
2. **Análise Textual e Morfológica (66 Livros):** *parsing* palavra por palavra no Texto Massorético (Hebraico e Aramaico Bíblico — OSHM/TEHMC) e no Novo Testamento Grego (Família 35, TR, Bizantino, NA28, SBL — Robinson).
3. **Crítica Textual e Analytics Linguístico:** comparação automatizada entre edições, concordância filtrada, co-ocorrência temática em janela de versículos, busca por padrão morfológico em português e estatísticas lexicais (*hapax legomena*).
4. **Septuaginta, Intertextualidade e Entidades:** texto grego da LXX (Brenton) com ajuste automático de versificação (`TVTMS`) e livros deuterocanônicos, 344.799 referências cruzadas ponderadas e 4.288 pessoas/lugares com genealogias (`TIPNR`).
5. **Roteiros Exegéticos Orquestrados:** 5 workflows acadêmicos prontos que encadeiam ferramentas na ordem metodológica correta (via MCP Prompts nativos e via Tool para Gemini Web).
6. **Plataforma, Segurança e Operação 24/7:** provedor OAuth 2.1 + PKCE nativo para Gemini Web, coexistência com API Key, auditoria por usuário, rate limiting e execução em `~196 MiB` de RAM na Oracle Cloud Always Free.

---

## 2. Matriz Resumida de Features

| ID | Domínio | Feature | Descrição Resumida | Ferramenta / Módulo |
| :--- | :--- | :--- | :--- | :--- |
| **F-01** | Léxicos | Consulta por Código Strong | Entrega lema, transliteração, etimologia/raiz semítica, glosas e verbetes completos (BDB no AT; Abbott-Smith + LSJ no NT) com 3 níveis de detalhe e paginação. | `lookup_strong` |
| **F-02** | Léxicos | Busca Multilíngue de Lemas | Localiza palavras em Hebraico (sem vogais), Grego (sem acentos, `ς→σ`), transliteração ou glosa em inglês com similaridade por trigramas (`pg_trgm`). | `search_lemma` |
| **F-03** | Texto & Morfologia | Parsing Palavra por Palavra | Desmonta de 1 a 30 versículos nos 66 livros com forma original, lema, Strong, morfologia decodificada em português e notas de variantes/Qere-Ketiv. | `parse_verse` |
| **F-04** | Crítica Textual | Comparador de Edições | Compara livro, capítulo ou faixa entre quaisquer duas tradições (`f35`, `tr`, `byz`, `na28`, `sbl` ou `mt`/`ketiv`), exibindo apenas versos divergentes. | `diff_editions` |
| **F-05** | Analytics | Concordância Contextual | Lista todas as ocorrências de um Strong ou lema com filtro de livro/edição, palavra em negrito no verso original e análise morfológica da forma flexionada. | `word_occurrences` |
| **F-06** | Analytics | Co-ocorrência Temática | Encontra passagens onde 2 ou 3 termos teológicos aparecem juntos no mesmo versículo ou em janela de `±1..3` versículos no mesmo capítulo. | `search_cooccurrences` |
| **F-07** | Analytics | Busca Morfológica Direta | Localiza construções gramaticais por código (Robinson/OSHM) ou em português/inglês (ex.: `"imperativo aoristo passivo"`, `"hiphil perfeito"`, `"wayyiqtol"`). | `search_morphology` |
| **F-08** | Analytics | Estatísticas e *Hapax Legomena* | Calcula densidade lexical, ranking de termos teológicos mais frequentes (filtrando palavras funcionais) e *hapax legomena* do testamento ou do livro. | `vocabulary_stats` |
| **F-09** | Intertextualidade | Referências Cruzadas Ponderadas | Retorna conexões bíblicas ranqueadas por votos (OpenBible/TSK), com filtro `ot_only`/`nt_only` e opção de já trazer o texto original. | `get_cross_references` |
| **F-10** | Entidades | Enciclopédia e Genealogias (`TIPNR`) | Desambigua homônimos (*Tiagos*, *Marias*, *Herodes*), mostra genealogia completa, Strongs, aliases PT→EN e todas as entidades de um versículo. | `lookup_entity` |
| **F-11** | Septuaginta | Paralelo TM × LXX (`TVTMS`) | Exibe a Septuaginta Grega (Brenton) corrigindo diferenças de numeração (`Sl 23 ↔ Sl 22`), lado a lado com o hebraico e ponte lexical Abbott-Smith. | `get_lxx_verse` |
| **F-12** | Septuaginta | Busca Textual na LXX | Pesquisa palavras ou expressões gregas sem acentos nos 39 livros protocanônicos da LXX, com opção de incluir os 16 livros deuterocanônicos. | `search_lxx` |
| **F-13** | Workflows | 5 Roteiros Exegéticos Prontos | Guia a IA passo a passo em `exegese_pericope`, `estudo_palavra`, `aparato_critico`, `panorama_entidade` e `preparo_expositivo` (Prompt nativo + Tool). | `get_study_template` + `ExegesisPrompts` |
| **F-14** | Plataforma | Normalização e Alinhamento Determinístico | Normaliza grego politônico/hebraico massorético, traduz ~150 entidades PT→EN, alinha Família 35 em 5 níveis (`99,81%`) e materializa `1.309` *Ketiv*. | `Domain` + `Etl` |
| **F-15** | Segurança | OAuth 2.1 + PKCE & Gestão de Usuários | Provedor OAuth nativo aceito pelo Gemini Web (DCR, PKCE `S256`, JWT, refresh rotativo), fallback `MCP_API_KEY`, rate limit por IP e auditoria via `users-oci.sh`. | `Server/Auth` + `users-oci.sh` |

---

## 3. Cobertura Canônica e Tradições Textuais

| Escopo | Livros | Edição Padrão | Edições Alternativas / Paralelas | Sistema Morfológico |
| :--- | :---: | :--- | :--- | :--- |
| **Antigo Testamento (Protocanônico)** | 39 | **Texto Massorético (`mt`)** — WLC / Leningrado (Qere) | **`ketiv`** (1.309 leituras materializadas), **`all`**, paralelo **LXX Brenton** | **OSHM / TEHMC** (Hebraico + Aramaico Bíblico) |
| **Septuaginta (Deuterocanônicos)** | 16 | **LXX Brenton (`grcbrent`)** — *Codex Vaticanus* | — | Texto grego integral + busca sem acentos |
| **Novo Testamento** | 27 | **Família 35 (`f35`)** — *Wilbur Pickering* (`99,81%` alinhado) | **`tr`** (*Textus Receptus*), **`byz`** (Bizantino), **`na28`**, **`sbl`**, **`all`** | **Robinson** (decodificado para português) |

---

## 4. Resumo do Acervo Quantitativo Ingerido

| Categoria | Volume no PostgreSQL 17 |
| :--- | :---: |
| Entradas lexicográficas unificadas (`lexicon_entries`: Strong + TBESG + TBESH) | **24.305** |
| Verbetes Brown-Driver-Briggs integrais (`lexicon_bdb`) | **12.297** |
| Verbetes Liddell-Scott-Jones integrais (`lexicon_lsj`) | **10.957** |
| Verbetes Abbott-Smith com sinônimos e equivalentes LXX (`lexicon_abbott_smith`) | **5.896** |
| Tokens do Antigo Testamento Massorético (`ot_tokens`: Hebraico + Aramaico + Ketiv) | **306.943** |
| Tokens do Novo Testamento TAGNT (`nt_tokens`: TR/Byz/NA28/SBL) | **145.593** |
| Tokens do Novo Testamento Família 35 (`f35_tokens`, 7.954 versos) | **140.258** |
| Versículos da Septuaginta Grega (`lxx_verses`: 22.365 proto + 5.915 deutero) | **28.280** |
| Mapeamentos de versificação Standard ↔ LXX (`versification_map`) | **4.232** |
| Referências cruzadas ponderadas (`cross_references`) | **344.799** |
| Entidades bíblicas desambiguadas (`biblical_entities` / `entity_references`) | **4.288** / **32.072** |
