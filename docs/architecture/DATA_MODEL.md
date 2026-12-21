# Modelo de Dados e Dicionário do Banco (PostgreSQL 17)

O banco de dados relacional do **Biblical Exegesis MCP Server** roda sobre **PostgreSQL 17** com as extensões `pg_trgm` (similaridade por trigramas) e `unaccent` (normalização ASCII). Ele é composto por **21 tabelas** organizadas em **5 migrações SQL idempotentes** sob [`db/init/`](../../db/init/).

---

## 1. Diagrama Entidade-Relacionamento (21 Tabelas)

```mermaid
erDiagram
    bible_books ||--o{ nt_tokens : "contem"
    bible_books ||--o{ f35_verses : "contem"
    bible_books ||--o{ f35_tokens : "contem"
    bible_books ||--o{ ot_tokens : "contem"
    bible_books ||--o{ lxx_verses : "contem"
    bible_books ||--o{ cross_references : "origem_destino"
    bible_books ||--o{ entity_references : "menciona"
    bible_books ||--o{ versification_map : "mapeia_std_lxx"

    biblical_entities ||--o{ entity_references : "ocorre_em"

    lexicon_entries ||--o{ lexicon_abbott_smith : "strong_code"
    lexicon_entries ||--o{ lexicon_lsj : "base_strong_code"
    lexicon_entries ||--o{ lexicon_bdb : "base_strong_code"

    oauth_users ||--o{ oauth_auth_codes : "autoriza"
    oauth_users ||--o{ oauth_refresh_tokens : "possui"
    oauth_users ||--o{ oauth_usage_logs : "audita"
    oauth_clients ||--o{ oauth_auth_codes : "solicita"
    oauth_clients ||--o{ oauth_refresh_tokens : "recebe"

    bible_books {
        smallint book_id PK
        varchar osis_code UK
        varchar usfm_code UK
        text name_en
        text name_pt
        varchar testament
        varchar canon
    }

    lexicon_entries {
        varchar strong_code PK
        varchar base_strong_code
        varchar language
        text lemma
        text lemma_normalized
        text short_gloss
        text root_hebrew
        tsvector search_vector
    }

    lexicon_abbott_smith {
        serial id PK
        varchar strong_code
        text headword
        text_arr lxx_equivalents
        text_arr synonyms
        jsonb senses_json
    }

    lexicon_lsj {
        serial id PK
        varchar strong_code
        varchar base_strong_code
        text full_markdown
        int char_length
    }

    lexicon_bdb {
        serial id PK
        varchar bdb_id
        varchar strong_code
        varchar base_strong_code
        text full_markdown
        int char_length
    }

    nt_tokens {
        bigserial id PK
        smallint book_id FK
        smallint chapter
        smallint verse
        text surface_form
        varchar base_strong_code
        varchar morph_code
        bool in_tr
        bool in_byz
        bool in_na28
        bool in_sbl
    }

    f35_verses {
        smallint book_id PK
        smallint chapter PK
        smallint verse PK
        text verse_text
    }

    f35_tokens {
        bigserial id PK
        smallint book_id FK
        smallint chapter
        smallint verse
        text surface_form
        varchar base_strong_code
        varchar morph_code
        varchar alignment_status
    }

    ot_tokens {
        bigserial id PK
        smallint book_id FK
        smallint chapter
        smallint verse
        text surface_form
        varchar base_strong_code
        varchar morph_code
        varchar language
        bool in_mt
        bool in_ketiv
    }

    lxx_verses {
        smallint book_id PK
        smallint chapter PK
        smallint verse PK
        varchar lxx_ref
        text verse_text
        text text_normalized
        varchar canon
    }

    versification_map {
        smallint std_book_id PK
        smallint std_chapter PK
        smallint std_verse PK
        smallint lxx_book_id PK
        smallint lxx_chapter PK
        smallint lxx_verse PK
    }

    cross_references {
        bigserial id PK
        smallint from_book_id FK
        smallint to_book_id FK
        int votes
    }

    biblical_entities {
        int entity_id PK
        text unique_name UK
        text display_name
        varchar category
        varchar_arr all_strongs
        int total_refs
    }

    entity_references {
        int entity_id PK
        smallint book_id PK
        smallint chapter PK
        smallint verse PK
    }

    etl_metadata {
        varchar source_name PK
        varchar version_ref
        int record_count
        timestamptz ingested_at
    }

    oauth_users {
        uuid user_id PK
        varchar email UK
        text password_hash
        varchar role
        bool is_active
    }

    oauth_invites {
        varchar code PK
        int max_uses
        int uses_count
        bool is_active
    }

    oauth_clients {
        varchar client_id PK
        varchar client_name
        text_arr redirect_uris
    }

    oauth_auth_codes {
        varchar code_hash PK
        varchar client_id FK
        uuid user_id FK
        varchar code_challenge
        bool used
    }

    oauth_refresh_tokens {
        varchar token_hash PK
        varchar client_id FK
        uuid user_id FK
        bool revoked
    }

    oauth_usage_logs {
        bigserial id PK
        uuid user_id FK
        varchar actor_label
        varchar mcp_method
        smallint status_code
    }
```

---

## 2. Histórico e Papel das 5 Migrações SQL (`db/init/`)

| Arquivo | Bloco | Tabelas / Alterações Criadas |
| :--- | :--- | :--- |
| [`001_schema.sql`](../../db/init/001_schema.sql) | Base NT | Extensões `pg_trgm` e `unaccent`; `bible_books`, `lexicon_entries`, `lexicon_abbott_smith`, `lexicon_lsj`, `nt_tokens`, `f35_verses`, `f35_tokens`, `etl_metadata`. |
| [`002_ot_schema.sql`](../../db/init/002_ot_schema.sql) | AT Massorético | Estende `bible_books` (`testament`) e `lexicon_entries` (`language`, `root_hebrew`, `twot_ref`, `occurrences_mt`); cria `lexicon_bdb` e `ot_tokens`. |
| [`003_analytics_indexes.sql`](../../db/init/003_analytics_indexes.sql) | Bloco 1 | Índices de `morph_code` e índices compostos `(book_id, base_strong_code)` em `f35_tokens`, `nt_tokens` e `ot_tokens` para `search_morphology`, `search_cooccurrences` e `vocabulary_stats`. |
| [`004_bloco2_datasets.sql`](../../db/init/004_bloco2_datasets.sql) | Bloco 2 | Estende `bible_books` (`canon`); cria `cross_references`, `biblical_entities`, `entity_references`, `lxx_verses` e `versification_map`. |
| [`005_oauth_users.sql`](../../db/init/005_oauth_users.sql) | Bloco 4 | Cria `oauth_users`, `oauth_invites`, `oauth_clients`, `oauth_auth_codes`, `oauth_refresh_tokens` e `oauth_usage_logs`. |

> **Regra de Idempotência e Preservação:**
> - Todas as 5 migrações utilizam `IF NOT EXISTS` e podem ser reaplicadas sem erro sobre volumes já existentes.
> - A migração `005_oauth_users.sql` também é garantida automaticamente no startup do `mcp-server` via `OAuthRepository.EnsureSchemaAsync()`, evitando exigir re-ETL em atualizações.
> - O pipeline ETL **nunca** executa `TRUNCATE` sobre qualquer tabela `oauth_*`, garantindo que contas de usuários, convites, clientes registrados e logs sobrevivam integralmente a recargas de datasets.

---

## 3. Dicionário Resumido por Grupo de Tabelas

### 3.1 Catálogo e Auditoria ETL
- **`bible_books`:** catálogo dos 66 livros protocanônicos (`1..66`) + 16 deuterocanônicos da LXX, com `osis_code`, `usfm_code`, nomes PT/EN, `aliases TEXT[]`, `testament` (`OT`/`NT`) e `canon` (`protocanonical`/`deuterocanonical`).
- **`etl_metadata`:** trilha de auditoria de cada uma das 20 fontes ingeridas (`source_name`, `source_url`, `version_ref`, `file_sha256`, `record_count`, `ingested_at`), exposta em `/health`.

### 3.2 Léxicos (4 tabelas)
- **`lexicon_entries` (`24.305` registros):** tabela mestre unificada de Strong Grego (`G0001–G5624`), TBESG estendido, Strong Hebraico/Aramaico (`H0001–H8674`) e metadados CC BY 4.0 do TBESH; armazena contagens pré-computadas (`occurrences_f35`, `occurrences_tr`, `occurrences_byz`, `occurrences_na28`, `occurrences_mt`) e `search_vector TSVECTOR`.
- **`lexicon_abbott_smith` (`5.896`):** verbetes TEI XML com `lxx_equivalents TEXT[]`, `synonyms TEXT[]`, `senses_json JSONB` e `full_markdown`.
- **`lexicon_lsj` (`10.957`):** Liddell-Scott-Jones completo (`0–5624` + `extra`) com `summary_markdown`, `full_markdown` e `char_length` para paginação determinística.
- **`lexicon_bdb` (`12.297`):** Brown-Driver-Briggs integral da OpenScriptures com `bdb_id`, `twot_ref`, `summary_markdown`, `full_markdown` e `char_length`.

### 3.3 Corpus Textual (5 tabelas)
- **`ot_tokens` (`306.943`):** tokens do Texto Massorético (`TAHOT`), contendo `surface_form`, `segmented_form`, `hebrew_ref` (BHS), `prefix_suffix_strongs`, `language` (`heb`/`arc`), `in_mt` (Qere/Leningrado) e `in_ketiv` (`1.309` leituras materializadas).
- **`nt_tokens` (`145.593`):** tokens amalgamados do `TAGNT` com flags booleanas por edição (`in_tr`, `in_byz`, `in_na28`, `in_sbl`), `secondary_strong_codes`, `edition_group` e `variant_note`.
- **`f35_verses` (`7.954`) e `f35_tokens` (`140.258`):** texto fiel da Família 35 (*Wilbur Pickering*) e tokens alinhados com coluna `alignment_status` (`exact_verse_match`, `spelling_variant_match`, `elision_match`, `unambiguous_form_match`, `lemma_only_match` ou `untagged_f35_variant`).
- **`lxx_verses` (`28.280`) e `versification_map` (`4.232`):** texto grego da Septuaginta de Brenton (`text_normalized` sem acentos) e deslocamentos Standard ↔ LXX (`TVTMS`).

### 3.4 Intertextualidade e Entidades (3 tabelas)
- **`cross_references` (`344.799`):** arestas direcionadas `(from_book_id, from_chapter, from_verse) → (to_book_id, to_chapter, to_verse_start..end)` ponderadas por `votes`.
- **`biblical_entities` (`4.288`) e `entity_references` (`32.072`):** entidades `TIPNR` com arrays `all_strongs`/`original_forms`, colunas genealógicas (`parents`, `siblings`, `partners`, `offspring`) e tabela pivô de ocorrências por versículo.

### 3.5 OAuth 2.1 e Auditoria (6 tabelas)
- **`oauth_users`:** contas (`UUID`), e-mail único, hash `PBKDF2-SHA256`, `role`, `is_active`, `invite_code_used` e `last_seen_at`.
- **`oauth_invites`:** códigos de convite com limite (`max_uses`), contador (`uses_count`) e expiração opcional.
- **`oauth_clients`:** clientes registrados dinamicamente via RFC 7591 (ex.: Gemini Web).
- **`oauth_auth_codes`:** códigos de autorização de uso único armazenados como hash SHA-256 + `code_challenge` PKCE.
- **`oauth_refresh_tokens`:** refresh tokens rotativos armazenados como hash SHA-256 com flag `revoked`.
- **`oauth_usage_logs`:** log de auditoria por requisição (`user_id`, `actor_label`, `client_id`, `http_method`, `path`, `mcp_method`, `status_code`, `created_at`).

---

## 4. Estratégia de Indexação (Desempenho em 1 GB RAM)

| Técnica de Índice | Onde é Aplicada | Benefício Principal |
| :--- | :--- | :--- |
| **`GIN (gin_trgm_ops)`** | `lexicon_entries` (`lemma_normalized`, `transliteration_normalized`, `short_gloss`), `biblical_entities.display_name_norm`, `lxx_verses.text_normalized` | Busca fuzzy e substring sem acentos/niqqud em milissegundos sem full table scan. |
| **Índices Parciais (`WHERE`)** | `nt_tokens` (`in_tr`, `in_byz`, `in_na28`), `ot_tokens` (`in_mt`, `in_ketiv`), `oauth_refresh_tokens` (`revoked = FALSE`) | Reduz drasticamente o tamanho dos índices em disco/RAM e acelera concordâncias por edição. |
| **`GIN` em Arrays (`TEXT[]`/`VARCHAR[]`)** | `secondary_strong_codes`, `prefix_suffix_strongs`, `all_strongs`, `original_forms` | Consultas `@>` (contém Strong secundário ou forma original) com tempo logarítmico. |
| **Índices Compostos de Referência** | `(book_id, chapter, verse, word_position)` e `(book_id, base_strong_code)` | Acelera `parse_verse`, `diff_editions`, `search_cooccurrences` e `vocabulary_stats`. |
| **Índice Ordenado `DESC`** | `idx_xref_from (..., votes DESC)` e `idx_oauth_usage_time (created_at DESC)` | Elimina `Sort` em disco nas consultas mais frequentes de referências cruzadas e auditoria. |
