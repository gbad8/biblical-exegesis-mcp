# Pipeline ETL, Parsers e Auditoria de Licenças (Commercial-Safe)

O projeto [`BiblicalExegesisMcp.Etl`](../../src/BiblicalExegesisMcp.Etl/) é responsável por baixar, validar, normalizar, alinhar e ingerir os **20 datasets acadêmicos abertos** declarados em [`datasets.json`](../../src/BiblicalExegesisMcp.Etl/datasets.json) para dentro do PostgreSQL 17.

---

## 1. Arquitetura do Pipeline de Ingestão

```mermaid
flowchart LR
    Manifest["datasets.json\n(20 fontes fixadas por SHA)"] --> DL["DatasetDownloader\n(HTTP + Cache + SHA-256)"]
    DL --> Parsers["14 Parsers Especializados\n(XML / TEI / TSV / VPL ZIP)"]
    Parsers --> Aligner["Alinhador F35 (5 níveis)\n+ Materialização Ketiv"]
    Aligner --> Copy["NpgsqlBinaryImporter\n(COPY binário em streaming)"]
    Copy --> DB[("PostgreSQL 17\nANALYZE completo")]
```

### Garantias Operacionais do ETL
1. **Reprodutibilidade:** todas as fontes hospedadas no GitHub estão pinadas por **commit SHA exato** em `datasets.json` e gravam `file_sha256` + `record_count` em `etl_metadata`.
2. **Cache Local:** arquivos baixados ficam no volume Docker `etl_cache`, permitindo reexecuções rápidas sem redownload.
3. **Resiliência em VM de 1 GB RAM (`VM.Standard.E2.1.Micro`):**
   - `CommandTimeout = 600s` e `KeepAlive = 30s` na conexão Npgsql (evita `TimeoutException` durante `Complete()` do `COPY` binário em `1/8 OCPU`).
   - `SET LOCAL synchronous_commit = off` dentro da transação de carga em lote para eliminar gargalo de `fsync` por registro.
   - `ANALYZE` executado ao final da carga para atualizar estatísticas do planejador de queries.
   - Tempo real medido na OCI `E2.1.Micro`: **`~339 segundos`** para todos os 20 datasets (~`1 milhão+` de linhas).
4. **Preservação OAuth:** o ETL reinicializa apenas as 15 tabelas de corpus/léxico — **jamais toca** nas 6 tabelas `oauth_*`.

---

## 2. Inventário dos 14 Parsers (`src/BiblicalExegesisMcp.Etl/Parsers/`)

| Parser | Entrada(s) | Tabela(s) Destino | Observações Técnicas |
| :--- | :--- | :--- | :--- |
| `StrongsGreekParser` | `strongsgreek.xml` | `lexicon_entries` | Extrai os 5.624 verbetes originais de Strong (derivação, definição, KJV). |
| `StepBibleLexiconParser` | `tbesg.txt`, `tflsj_0_5624.txt`, `tflsj_extra.txt` | `lexicon_entries`, `lexicon_lsj` | Mescla glosas/definições TBESG e converte HTML do LSJ via `HtmlToMarkdownConverter`. |
| `AbbottSmithParser` | `abbott-smith.tei.xml` | `lexicon_abbott_smith` | Extrai acepções estruturadas (`senses_json`), sinônimos e equivalentes hebraicos da LXX. |
| `TagntParser` | `tagnt_mat_jhn.txt`, `tagnt_act_rev.txt` | `nt_tokens` | Materializa Colunas 6/7 e flags `in_tr`, `in_byz`, `in_na28`, `in_sbl`, `secondary_strong_codes`. |
| `Family35ParserAndAligner` | `grcf35_vpl.zip` + `nt_tokens` | `f35_verses`, `f35_tokens` | Separa travessões fundidos e alinha tokens F35 contra TAGNT em 5 níveis determinísticos. |
| `StrongsHebrewParser` | `HebrewStrong.xml`, `LexicalIndex.xml` | `lexicon_entries` | Ingestão dos 8.674 verbetes Strong Hebraico/Aramaico + raízes e códigos TWOT. |
| `BdbLexiconParser` | `BrownDriverBriggs.xml` | `lexicon_bdb` | Converte XML acadêmico do BDB em resumo e Markdown integral (`12.297` verbetes). |
| `TbeshParser` | `tbesh.txt` | `lexicon_entries` | Extrai **exclusivamente** campos sob CC BY 4.0 (`dStrong`, glosas curtas, transliterações), descartando textos de terceiros. |
| `TahotParser` | `tahot_*.txt` (4 arquivos) | `ot_tokens` | Ingestão de `306.943` tokens WLC/Leningrado (Hebraico + Aramaico) + materialização de `1.309` leituras *Ketiv*. |
| `CrossReferenceParser` | `cross_references.zip` | `cross_references` | Carrega `344.799` pares ranqueados por votos (somente grafo, sem texto bíblico ESV). |
| `TipnrParser` | `tipnr.txt` | `biblical_entities`, `entity_references` | Ingestão de `4.288` entidades desambiguadas, genealogias e `32.072` vínculos versículo-entidade. |
| `LxxBrentonParser` | `grcbrent_vpl.zip` | `lxx_verses` | Extrai `28.280` versículos gregos (22.365 protocanônicos + 5.915 deuterocanônicos) com normalização sem acentos. |
| `TvtmsVersificationParser` | `tvtms.txt` | `versification_map` | Mapeia `4.232` deslocamentos de capítulo/versículo entre numeração padrão e LXX Brenton. |
| `HtmlToMarkdownConverter` | *(utilitário)* | — | Converte markup HTML/XML de LSJ/BDB em Markdown limpo e legível por LLMs. |

---

## 3. Destaques Algorítmicos de Precisão

### 3.1 Alinhador Conservador da Família 35 em 5 Níveis
O texto da Família 35 (`eBible grcf35_vpl.zip`) é fornecido como texto puro sem etiquetas morfológicas. Para alinhá-lo ao `TAGNT` com **zero alucinação**:
1. **Pré-processamento de travessões:** tokens fundidos por em-dash/en-dash (`Χριστός—οὐκ`, 403 ocorrências no VPL) são divididos em tokens distintos preservando `—` em `punctuation_after`.
2. **Alinhamento em cascata de 5 níveis:**
   - **Nível 1 (`exact_verse_match` — `138.581` tokens):** correspondência exata de forma normalizada no mesmo versículo (priorizando ordem posicional).
   - **Nível 2 (`spelling_variant_match` — `866` tokens):** diferenças ortográficas determinísticas no mesmo versículo (nu móvel, crase, itacismo conhecido).
   - **Nível 3 (`elision_match` — `13` tokens):** formas elididas correspondentes no mesmo versículo (`ἀλλ’` ↔ `ἀλλά`, `δι’` ↔ `διά`).
   - **Nível 4 (`unambiguous_form_match` — `427` tokens):** forma flexionada presente no corpus NT com **único** `(strong_code, morph_code)` inequívoco em todo o NT.
   - **Nível 5 (`lemma_only_match` — `98` tokens):** forma com múltiplas análises morfológicas possíveis, mas **único** `(strong_code, lemma)` inequívoco — preenche Strong/lema e deixa `morph_code = NULL`.
   - **Sem chute (`untagged_f35_variant` — `273` tokens):** variantes genuinamente exclusivas ou ambíguas permanecem sem Strong/morfologia inventados.
- **Resultado final:** **`99,81%`** de cobertura em Strong/lema e **`99,74%`** em morfologia sobre `140.258` tokens em `7.954` versículos.

### 3.2 Materialização de Leituras *Ketiv* no `TahotParser`
No arquivo `TAHOT`, várias leituras *Ketiv* aparecem embutidas na anotação `Q(K)`/`Q(k)` da mesma linha do *Qere*. O `TahotParser` detecta esses padrões, ignora prefixos gramaticais `H9xxx` ao resolver o Strong raiz e materializa **`1.309` tokens adicionais** com `in_ketiv = TRUE` e `in_mt = FALSE`, habilitando `diff_editions("Gn 27", "mt", "ketiv")` e `parse_verse(..., edition="ketiv")`.

---

## 4. Auditoria de Licenciamento (100% Commercial-Safe)

### 4.1 Matriz de Conformidade das 20 Fontes Ingeridas

| Fonte (`source_name`) | Escopo | Registros | Commit / Versão | Licença | Uso Comercial / Servidor IA |
| :--- | :---: | :---: | :--- | :--- | :---: |
| `strongs_greek` | NT | 5.624 | `dd6758b8` | Domínio Público / CC BY-SA (MorphGNT XML) | Permitido |
| `stepbible_tbesg` | NT | 11.035 | `5de0a47f` | **CC BY 4.0** (STEPBible / Tyndale House) | Permitido |
| `stepbible_tflsj_main` + `extra` | NT | 10.957 | `5de0a47f` | **CC BY 4.0** (LSJ 1940 + STEPBible) | Permitido |
| `stepbible_tagnt_mat_jhn` + `act_rev` | NT | 145.593 | `5de0a47f` | **CC BY 4.0** | Permitido |
| `abbott_smith` | NT | 5.896 | `8c00cb24` | Domínio Público (1922) / CC BY-SA TEI | Permitido |
| `ebible_grcf35` | NT | 140.258 | `ebible-grcf35-vpl` | Domínio Público / eBible redistribuível | Permitido |
| `openscriptures_hebrew_strong` | AT | 8.674 | `21c9add1` | **Domínio Público / CC BY 4.0** | Permitido |
| `openscriptures_lexical_index` | AT | 8.673 | `21c9add1` | **Domínio Público / CC BY 4.0** | Permitido |
| `openscriptures_bdb` | AT | 12.297 | `21c9add1` | **Domínio Público (1906) / CC BY 4.0** | Permitido |
| `stepbible_tbesh` *(somente CC BY)* | AT | 11.682 | `5de0a47f` | **CC BY 4.0** (campos de terceiros descartados) | Permitido |
| `stepbible_tahot_*` (4 arquivos) | AT | 306.943 | `5de0a47f` | **CC BY 4.0** (WLC + STEPBible) | Permitido |
| `openbible_cross_references` | AT+NT | 344.799 | `openbible-cc-by` | **CC BY 4.0** (apenas grafo + votos) | Permitido |
| `stepbible_tipnr` | AT+NT | 4.288 | `5de0a47f` | **CC BY 4.0** | Permitido |
| `ebible_grcbrent` | LXX | 28.280 | `ebible-grcbrent-vpl` | **Domínio Público** (Brenton, 1851) | Permitido |
| `stepbible_tvtms` | LXX | 4.232 | `5de0a47f` | **CC BY 4.0** | Permitido |

### 4.2 Datasets Explicitamente Rejeitados por Risco Jurídico
- **Rahlfs-Hanhart 1935 (LXX):** copyright da *Deutsche Bibelgesellschaft* e derivações frequentemente sob `CC BY-NC-SA` (cláusula não-comercial) — substituído pela **Septuaginta de Brenton** (Domínio Público).
- **`eliranwong/LXX-Swete-1930`:** licenciado sob **`GPL-3.0`** (copyleft forte incompatível com projetos MIT/comerciais fechados).
- **Texto ESV no OpenBible.info:** direitos autorais restritivos da Crossway — ingerimos exclusivamente o arquivo de grafo numérico + votos (`CC BY 4.0`).
- **Definições de terceiros no `TBESH`:** descartadas no `TbeshParser`, substituídas integralmente pelo **BDB** de Domínio Público da OpenScriptures.
