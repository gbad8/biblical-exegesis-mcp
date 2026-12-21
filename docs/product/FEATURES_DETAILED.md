# Especificação Detalhada de Features

Este documento descreve em profundidade o funcionamento, regras de negócio, contratos de parâmetros, algoritmos internos, limites e casos de borda de **todas as 13 ferramentas MCP**, dos **5 roteiros exegéticos** e dos **módulos transversais** do **Biblical Exegesis MCP Server (`v2.4.0`)**.

Todas as ferramentas estão implementadas em [`ExegesisTools.cs`](../../src/BiblicalExegesisMcp.Server/Tools/ExegesisTools.cs) e devolvem **Markdown determinístico** formatado por [`MarkdownFormatter`](../../src/BiblicalExegesisMcp.Server/Formatting/MarkdownFormatter.cs).

---

## Grupo A — Léxicos e Descoberta de Termos

### 1. `lookup_strong`
- **Propósito:** Retornar o dossiê lexicográfico completo de um código Strong Grego (`Gxxxx`) ou Hebraico/Aramaico (`Hxxxx`).
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `code` | `string` | *(obrigatório)* | Aceita `G3056`, `3056` (assume grego se sem prefixo), `G0025A`, `H2617`, `H1254A` (normalizado por `StrongCodeNormalizer`). |
  | `detail_level` | `string` | `"standard"` | `"brief"`, `"standard"` ou `"full"`. |
  | `lsj_offset` | `int` | `0` | Offset em caracteres para paginação de verbetes extensos (LSJ ou BDB) no modo `"full"`. |
  | `lsj_max_chars` | `int` | `12000` | Janela máxima retornada por chamada (`1000..40000`). |
- **Comportamento por Idioma:**
  - **Grego (`Gxxxx`):** consulta `lexicon_entries` (TBESG + Strong's original + frequências F35/TR/Byz/NA28), `lexicon_abbott_smith` (acepções, sinônimos e equivalentes LXX) e `lexicon_lsj` (resumo em `standard`; verbete clássico integral paginado em `full`).
  - **Hebraico / Aramaico (`Hxxxx`):** consulta `lexicon_entries` (glosa TBESH CC BY 4.0, raiz semítica, código TWOT, Strong Hebraico, frequência TM) e `lexicon_bdb` (resumo em `standard`; verbete Brown-Driver-Briggs integral paginado em `full`).
- **Casos de Borda:**
  - Códigos estendidos `dStrong` (`H1254A`, `G0025A`) fazem match exato em `strong_code` com fallback para `base_strong_code` quando o verbete clássico (BDB/LSJ/Abbott-Smith) é indexado pela raiz numérica.
  - Código inexistente retorna aviso amigável sugerindo `search_lemma`.

### 2. `search_lemma`
- **Propósito:** Descobrir códigos Strong e lemas quando o usuário não conhece o código numérico.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `query` | `string` | *(obrigatório)* | Grego (com/sem acentos), Hebraico/Aramaico (com/sem *niqqud*), transliteração ASCII (`chesed`, `logos`) ou glosa em inglês (`covenant`, `grace`). |
  | `fuzzy` | `bool` | `true` | Quando `true`, ativa ranking por similaridade `pg_trgm`. |
  | `limit` | `int` | `15` | Clamped em `1..50`. |
  | `testament` | `string` | `"all"` | `"all"`, `"ot"` (`language IN ('heb','arc')`) ou `"nt"` (`language = 'grc'`). |
- **Algoritmo Interno:**
  - Normaliza `query` conforme o script detectado (`GreekNormalizer` remove diacríticos e converte `ς → σ`; `HebrewNormalizer` remove *niqqud*, cantilação e *maqaf*).
  - Executa busca híbrida priorizando match exato em `lemma_normalized`, `transliteration_normalized` e `short_gloss`, seguida por `tsvector` (`search_vector`) e similaridade trigrama `GIN` (`pg_trgm`).
- **Casos de Borda:** `query` vazia retorna instrução de uso; consultas sem resultados retornam tabela vazia sem inferir correspondências.

---

## Grupo B — Análise Textual e Crítica Textual

### 3. `parse_verse`
- **Propósito:** Entregar o texto original e a dissecação morfológica palavra por palavra de qualquer versículo ou perícope curta dos **66 livros**.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `reference` | `string` | *(obrigatório)* | Verso único ou faixa até **30 versículos** em PT ou EN (ex.: `Gn 1:1-3`, `Sl 23:1`, `Dn 7:13`, `Jo 1:1-5`, `1Jo 5:7-8`). |
  | `edition` | `string?` | `null` (`auto`) | AT: `"mt"` (padrão, WLC/Qere), `"ketiv"`, `"all"`. NT: `"f35"` (padrão), `"tr"`, `"byz"`, `"na28"`, `"sbl"`. |
  | `include_variants` | `bool` | `true` | Inclui Notas Massoréticas (Qere/Ketiv, versificação BHS) no AT ou quadro comparativo de variantes (F35/TR/Byz/NA28) no NT. |
- **Regras de Negócio:**
  - No **AT**, exibe `surface_form`, `segmented_form` (prefixos/sufixos segmentados), transliteração, lema, `strong_code` + `prefix_suffix_strongs`, código **OSHM/TEHMC** decodificado em português (`OshmMorphDecoder`, distinguindo Hebraico e Aramaico) e nota de versificação BHS (`hebrew_ref`) quando diferente da padrão.
  - No **NT (Família 35)**, exibe os tokens fiéis de `f35_tokens`; os raros tokens sem alinhamento seguro (`273` em todo o NT) são marcados explicitamente sem inventar morfologia.
  - Quando `include_variants=true` no NT, compara a passagem contra as tradições do `nt_tokens` (TAGNT) destacando acréscimos, omissões e substituições.

### 4. `diff_editions`
- **Propósito:** Automatizar crítica textual comparando duas edições ao longo de um capítulo, faixa ou livro inteiro e exibindo **apenas os versículos divergentes**.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `scope` | `string` | *(obrigatório)* | Livro (`1Jo`, `Jud`), capítulo (`1Jo 5`, `Mc 16`, `Gn 27`) ou faixa (`Jo 1:1-18`). |
  | `edition_a` | `string?` | `f35` (NT) / `mt` (AT) | NT: `f35`, `tr`, `byz`, `na28`, `sbl`; AT: `mt`, `ketiv`. |
  | `edition_b` | `string?` | `tr` (NT) / `ketiv` (AT) | Deve ser diferente de `edition_a`. |
  | `ignore_orthography` | `bool` | `true` | Ignora diferenças puramente ortográficas, acentuação, pontuação e nu móvel para focar em variantes substantivas. |
  | `limit` | `int` | `50` | Clamped em `1..100` versículos divergentes por página. |
  | `offset` | `int` | `0` | Paginação. |
- **Regras de Negócio:**
  - Reconstrói o texto de cada versículo nas duas tradições, compara sequências normalizadas e calcula estatística total (`X` versos divergentes de `Y` analisados).
  - No AT (`mt` vs `ketiv`), evidencia todas as divergências entre o texto lido (*Qere*) e o texto escrito (*Ketiv*) materializadas do `TAHOT`.

---

## Grupo C — Concordância, Sintaxe e Estatísticas

### 5. `word_occurrences`
- **Propósito:** Concordância canônica completa de um código Strong ou lema com contexto textual original e parsing da forma flexionada.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `lemma_or_strong` | `string` | *(obrigatório)* | Código Strong (`G3056`, `H2617`) ou lema grego/hebraico com ou sem diacríticos. |
  | `edition` | `string?` | `auto` | AT: `mt`, `ketiv`, `all`. NT: `f35`, `tr`, `byz`, `na28`, `sbl`, `all`. |
  | `book` | `string?` | `null` | Filtro opcional por livro em PT ou EN (`Gn`, `Sl`, `Is`, `Rom`, `1Co`). |
  | `limit` | `int` | `30` | Clamped em `1..100`. |
  | `offset` | `int` | `0` | Paginação. |
- **Regras de Negócio:**
  - Detecta o testamento automaticamente pelo prefixo (`H`/`G`) ou alfabeto do lema.
  - Considera também ocorrências em `secondary_strong_codes` (NT, ex.: crase/palavras compostas) e `prefix_suffix_strongs` quando aplicável.
  - Reconstrói o versículo destacando a ocorrência exata em **negrito** e exibe a decodificação morfológica em português.

### 6. `search_cooccurrences`
- **Propósito:** Localizar passagens onde 2 ou 3 conceitos lexicais aparecem juntos no mesmo versículo ou em proximidade imediata.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `strong_codes` | `string` | *(obrigatório)* | 2 ou 3 Strongs ou lemas separados por `,`, `;` ou `+` (ex.: `"G5485, G4102"` ou `"H2617, H0571"`). |
  | `edition` | `string?` | `auto` | `f35` (NT) / `mt` (AT) ou edição explícita. |
  | `book` | `string?` | `null` | Filtro opcional por livro em PT/EN. |
  | `window_verses` | `int` | `0` | `0` = mesmo versículo; `1..3` = janela de `±N` versículos dentro do **mesmo capítulo**. |
  | `limit` | `int` | `30` | Clamped em `1..50`. |
  | `offset` | `int` | `0` | Paginação. |
- **Casos de Borda:** Exige entre 2 e 3 termos válidos pertencentes ao mesmo testamento; janelas nunca cruzam fronteiras de capítulo para preservar coerência contextual.

### 7. `search_morphology`
- **Propósito:** Busca gramatical direta por código morfológico ou descrição linguística em português/inglês.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `pattern` | `string` | *(obrigatório)* | Código Robinson/OSHM parcial (`V-APM`, `V-RPP`, `N-GSF`, `HVhp`, `Vqw`, `AV`) ou expressão natural (`"imperativo aoristo passivo"`, `"hiphil perfeito"`, `"wayyiqtol"`, `"peal particípio"`). |
  | `strong_or_lemma` | `string?` | `null` | Restringe a busca gramatical a um termo específico (ex.: `H7725`, `G0025`). |
  | `book` | `string?` | `null` | Filtro opcional por livro. |
  | `edition` | `string?` | `auto` | `f35` (NT) / `mt` (AT) ou edição explícita. |
  | `limit` | `int` | `30` | Clamped em `1..100`. |
  | `offset` | `int` | `0` | Paginação. |
- **Algoritmo Interno (`MorphPatternTranslator`):**
  - Identifica automaticamente se a expressão descreve morfologia grega (Robinson) ou hebraica/aramaica (OSHM/TEHMC), combinando tempo, voz, modo, caso, número, gênero ou *binyan* (Qal, Niphal, Piel, Pual, Hiphil, Hophal, Hithpael, Peal, Pael, etc.) em uma expressão regular/padrão SQL indexada sobre `morph_code`.

### 8. `vocabulary_stats`
- **Propósito:** Produzir análise quantitativa de vocabulário e detectar *hapax legomena* de um livro ou capítulo.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `scope` | `string` | *(obrigatório)* | Livro (`1Ti`, `Jud`, `Sl`) ou capítulo (`Jo 1`, `Is 53`, `Sl 23`). |
  | `mode` | `string` | `"top"` | `"top"` (mais frequentes), `"hapax_testament"` (1 única ocorrência em todo o AT ou NT) ou `"hapax_book"` (1 única ocorrência no escopo). |
  | `edition` | `string?` | `auto` | `f35` (NT) / `mt` (AT) ou outra edição válida. |
  | `exclude_function_words` | `bool` | `true` | No modo `"top"`, remove artigos, conjunções, preposições e pronomes básicos para destacar vocabulário teológico. |
  | `limit` | `int` | `30` | Clamped em `1..100`. |
- **Métricas Entregues:** total de tokens, total de lemas únicos, densidade lexical (*Type-Token Ratio*), tabela com código Strong, lema, glosa e frequências (no escopo e no testamento inteiro).

---

## Grupo D — Intertextualidade, Entidades e Septuaginta

### 9. `get_cross_references`
- **Propósito:** Expor o grafo de `344.799` referências cruzadas ponderadas (*OpenBible.info / Treasury of Scripture Knowledge*).
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `reference` | `string` | *(obrigatório)* | 1 a 5 versículos (ex.: `Gn 1:1`, `Is 53:5`, `Sl 22:1-2`). |
  | `min_votes` | `int` | `1` | Pontuação mínima comunitária (`0` = todas; `10+` = citações/alusões fortes). |
  | `direction` | `string` | `"all"` | `"all"`, `"ot_only"` ou `"nt_only"`. |
  | `limit` | `int` | `20` | Clamped em `1..60`. |
  | `include_original_text` | `bool` | `true` | Quando `true`, busca e exibe o texto original (TM no AT; Família 35 ou `edition` no NT) de cada referência retornada. |
  | `edition` | `string?` | `null` (`f35`) | Edição do NT usada ao renderizar o texto grego. |

### 10. `lookup_entity`
- **Propósito:** Desambiguar e detalhar pessoas, lugares, povos e entidades bíblicas a partir do `STEPBible TIPNR` (`4.288` entidades, `32.072` vínculos versículo-entidade).
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `query` | `string?` | `null` | Nome PT/EN (`Tiago`, `Belém`, `Arão`, `Herod`), Strong (`H0175`, `G2424`) ou forma original. Opcional se `verse_reference` for preenchido. |
  | `category` | `string` | `"all"` | `"all"`, `"PERSON"`, `"PLACE"` ou `"OTHER"`. |
  | `verse_reference` | `string?` | `null` | Lista todas as pessoas e lugares mencionados na passagem (ex.: `Mt 2:1`, `Gn 14:18`). |
  | `include_references` | `bool` | `true` | Inclui lista de versículos onde cada entidade ocorre. |
  | `ref_limit` | `int` | `25` | Clamped em `1..60`. |
- **Regras de Negócio:**
  - `PortugueseEntityAliases` mapeia ~150 nomes bíblicos em português (ex.: `Tiago → James`, `Arão → Aaron`, `Belém → Bethlehem`, `Elias → Elijah`, `Moisés → Moses`) para os headwords do TIPNR antes da busca exata + `GIN pg_trgm`.
  - Exibe genealogia estruturada (`parents`, `siblings`, `partners`, `offspring`), `tribe_or_area`, `founder_or_origin`, `inhabitants`, link geográfico quando disponível, todos os Strongs associados e resumo biográfico.

### 11. `get_lxx_verse`
- **Propósito:** Consultar a Septuaginta Grega (Brenton / *Codex Vaticanus*, Domínio Público) com ajuste automático de versificação e ponte lexical para o hebraico.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `reference` | `string` | *(obrigatório)* | Referência do AT (39 livros) ou dos 16 livros deuterocanônicos da LXX (ex.: `Is 7:14`, `Sl 23:1-3`, `Jr 31:31`, `Sabedoria 2:12`). |
  | `compare_mt` | `bool` | `true` | Exibe o Texto Massorético lado a lado (para livros protocanônicos). |
  | `include_lexicon_links` | `bool` | `true` | Mapeia palavras gregas da LXX para Strong + equivalentes hebraicos documentados no `Abbott-Smith`. |
- **Mapeamento `TVTMS`:** Consulta `versification_map` (`4.232` deslocamentos) para converter automaticamente referências da numeração padrão para a numeração da LXX (ex.: `Sl 23:1` → `LXX Sl 22:1`; `Jr 31:31` → `LXX Jr 38:31`), exibindo aviso explícito do deslocamento aplicado.

### 12. `search_lxx`
- **Propósito:** Pesquisar palavras ou expressões gregas na Septuaginta sem precisar digitar acentos/espíritos.
- **Parâmetros:**
  | Parâmetro | Tipo | Padrão | Regras / Limites |
  | :--- | :--- | :--- | :--- |
  | `query` | `string` | *(obrigatório)* | Termo ou expressão grega (ex.: `παρθενος`, `διαθηκην καινην`, `σοφια`). |
  | `book` | `string?` | `null` | Filtro opcional por livro do AT ou deuterocanônico (ex.: `Is`, `Sl`, `Sabedoria`). |
  | `include_deuterocanonical` | `bool` | `false` | `false` = apenas 39 livros protocanônicos (`22.365` versos); `true` = inclui os 16 deuterocanônicos (`+5.915` versos). |
  | `limit` | `int` | `25` | Clamped em `1..60`. |
  | `offset` | `int` | `0` | Paginação. |
- **Regras de Negócio:** Normaliza `query` com `GreekNormalizer`, pesquisa via índice `GIN pg_trgm` sobre `lxx_verses.text_normalized`, destaca o trecho em negrito e exibe a referência paralela no TM sempre que houver divergência `TVTMS`.

---

## Grupo E — Workflows Exegéticos Orquestrados

### 13. `get_study_template` e os 5 `[McpServerPrompt]` Nativos
- **Propósito:** Padronizar estudos exegéticos rigorosos encadeando múltiplas tools na sequência acadêmica ideal, adaptando automaticamente o roteiro ao testamento do alvo (AT vs. NT).
- **Exposição Dual (`StudyTemplates.cs`):**
  - Clientes MCP completos (Antigravity, Gemini CLI) podem listar e invocar os 5 prompts nativos via `prompts/list` ([`ExegesisPrompts.cs`](../../src/BiblicalExegesisMcp.Server/Prompts/ExegesisPrompts.cs)).
  - Clientes focados em Tools (como **Gemini Web**) chamam a 13ª ferramenta `get_study_template(workflow, target, edition, edition_b)`.
- **Os 5 Roteiros Disponíveis:**
  | Workflow | Alvo Esperado | Cadeia de Ferramentas Orquestrada |
  | :--- | :--- | :--- |
  | **`exegese_pericope`** | Referência (`Is 7:14`, `Rm 8:28-30`) | `parse_verse` → `get_lxx_verse` (se AT) → `lookup_strong` (`full` nos termos-chave) → `lookup_entity` (`verse_reference`) → `get_cross_references`. |
  | **`estudo_palavra`** | Strong/Lema (`H2617`, `G5485`, `αγαπη`) | `search_lemma` (se não for código) → `lookup_strong` (`full`) → `word_occurrences` → `search_lxx` (ponte AT↔LXX↔NT) → `search_cooccurrences`. |
  | **`aparato_critico`** | Escopo (`1Jo 5`, `Mt 1`, `Gn 27`) | `diff_editions` → `parse_verse` (`include_variants=true` nos versos divergentes) → `get_lxx_verse` (se AT) → síntese de tradição textual. |
  | **`panorama_entidade`** | Nome/Strong (`Tiago`, `Belém`, `H0175`) | `lookup_entity` (desambiguação e genealogia) → `lookup_strong` (etimologia do nome) → `parse_verse` nas passagens-chave. |
  | **`preparo_expositivo`** | Perícope (`Ef 2:1-10`, `Sl 23:1-6`) | `parse_verse` → `vocabulary_stats` (eixo lexical dominante) → `search_morphology` (verbos/imperativos estruturantes) → `lookup_strong` → `get_cross_references` → esboço expositivo fiel ao texto. |

---

## Grupo F — Módulos Transversais de Domínio e Plataforma

1. **Normalização Linguística (`Domain/Normalization/`):**
   - `GreekNormalizer`: decompõe Unicode NFD, remove todos os diacríticos politônicos (acentos, espíritos, iota subscrito), converte para minúsculas e normaliza sigma final (`ς → σ`).
   - `HebrewNormalizer`: remove pontos vocálicos (*niqqud*, `U+05B0–U+05BD`), marcas de cantilação (*te'amim*, `U+0591–U+05AF`) e normaliza separadores (*maqaf*).
   - `StrongCodeNormalizer`: padroniza códigos (`3056 → G3056`, `H430 → H0430`, preservando sufixos estendidos `A/B/G` para `dStrong` e extraindo `base_strong_code`).
2. **Decodificação Morfológica (`Domain/Morphology/`):**
   - `RobinsonMorphDecoder`: traduz códigos de morfologia grega do NT (ex.: `V-APM-2P` → *"Verbo — Aoristo Passivo Imperativo — 2ª pessoa do plural"*) para português legível.
   - `OshmMorphDecoder`: traduz códigos OSHM/TEHMC de Hebraico (`H...`) e Aramaico Bíblico (`A...`), incluindo prefixos múltiplos (`HR/Ncfsa`), *binyanim*, estados (absoluto/construto) e sufixos pronominais.
3. **Catálogo Canônico e Parser de Referências (`Domain/References/`):**
   - `BibleBookCatalog` cobre os **66 livros protocanônicos** (`book_id` `1..66`) + **16 livros deuterocanônicos da LXX**, aceitando nomes completos e abreviações em português e inglês (com ou sem acentos).
   - `ReferenceParser` interpreta referências únicas, faixas de versículos (`Jo 1:1-5`), capítulos inteiros (`1Jo 5`) e livros inteiros (`Jud`).
4. **Autenticação Híbrida e Auditoria (`Server/Auth/` + `Server/Middleware/`):**
   - Detalhados integralmente em [`docs/technical/SECURITY_AND_OAUTH.md`](../technical/SECURITY_AND_OAUTH.md).
