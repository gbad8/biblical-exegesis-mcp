-- Biblical Exegesis MCP Server — Migration 004: Bloco 2 (100% Comercial-Safe Datasets)
-- OpenBible Cross-References (CC BY 4.0), STEPBible TIPNR (CC BY 4.0),
-- Brenton Greek Septuagint (Public Domain), STEPBible TVTMS Versification (CC BY 4.0).
-- Idempotent and tuned for Oracle Cloud E2.1.Micro (1 GB RAM).

-- 1. Extend bible_books with canon classification (protocanonical vs deuterocanonical LXX)
ALTER TABLE bible_books
    ADD COLUMN IF NOT EXISTS canon VARCHAR(20) NOT NULL DEFAULT 'protocanonical';

-- 2. OpenBible.info Cross-References (TSK + community weights, CC BY 4.0, no ESV text)
CREATE TABLE IF NOT EXISTS cross_references (
    id              BIGSERIAL PRIMARY KEY,
    from_book_id    SMALLINT NOT NULL REFERENCES bible_books(book_id),
    from_chapter    SMALLINT NOT NULL,
    from_verse      SMALLINT NOT NULL,
    to_book_id      SMALLINT NOT NULL REFERENCES bible_books(book_id),
    to_chapter      SMALLINT NOT NULL,
    to_verse_start  SMALLINT NOT NULL,
    to_verse_end    SMALLINT NOT NULL,
    votes           INTEGER  NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_xref_from ON cross_references (from_book_id, from_chapter, from_verse, votes DESC);
CREATE INDEX IF NOT EXISTS idx_xref_to   ON cross_references (to_book_id, to_chapter, to_verse_start, votes DESC);

-- 3. STEPBible TIPNR (People, Places, Other Entities, Genealogies, Exhaustive References — CC BY 4.0)
CREATE TABLE IF NOT EXISTS biblical_entities (
    entity_id           INTEGER PRIMARY KEY,
    unique_name         TEXT          NOT NULL UNIQUE,
    display_name        TEXT          NOT NULL,
    display_name_norm   TEXT          NOT NULL,
    category            VARCHAR(16)   NOT NULL,
    entity_type         VARCHAR(48),
    unified_strong      VARCHAR(24),
    all_strongs         VARCHAR(24)[] NOT NULL DEFAULT '{}',
    original_forms      TEXT[]        NOT NULL DEFAULT '{}',
    description         TEXT,
    tribe_or_area       TEXT,
    parents             TEXT,
    siblings            TEXT,
    partners            TEXT,
    offspring           TEXT,
    founder_or_origin   TEXT,
    inhabitants         TEXT,
    google_map_url      TEXT,
    briefest            TEXT,
    brief               TEXT,
    short_bio           TEXT,
    article             TEXT,
    total_refs          INTEGER       NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS idx_entities_name_norm ON biblical_entities (display_name_norm);
CREATE INDEX IF NOT EXISTS idx_entities_name_trgm ON biblical_entities USING GIN (display_name_norm gin_trgm_ops);
CREATE INDEX IF NOT EXISTS idx_entities_strongs   ON biblical_entities USING GIN (all_strongs);
CREATE INDEX IF NOT EXISTS idx_entities_forms     ON biblical_entities USING GIN (original_forms);
CREATE INDEX IF NOT EXISTS idx_entities_category  ON biblical_entities (category);

CREATE TABLE IF NOT EXISTS entity_references (
    entity_id   INTEGER  NOT NULL REFERENCES biblical_entities(entity_id) ON DELETE CASCADE,
    book_id     SMALLINT NOT NULL REFERENCES bible_books(book_id),
    chapter     SMALLINT NOT NULL,
    verse       SMALLINT NOT NULL,
    dstrong     VARCHAR(24),
    PRIMARY KEY (entity_id, book_id, chapter, verse)
);

CREATE INDEX IF NOT EXISTS idx_entity_refs_verse ON entity_references (book_id, chapter, verse);

-- 4. Greek Septuagint (eBible.org grcbrent — Sir Lancelot Brenton / Vaticanus — Public Domain)
CREATE TABLE IF NOT EXISTS lxx_verses (
    book_id         SMALLINT    NOT NULL REFERENCES bible_books(book_id),
    chapter         SMALLINT    NOT NULL,
    verse           SMALLINT    NOT NULL,
    lxx_ref         VARCHAR(32) NOT NULL,
    verse_text      TEXT        NOT NULL,
    text_normalized TEXT        NOT NULL,
    canon           VARCHAR(20) NOT NULL DEFAULT 'protocanonical',
    PRIMARY KEY (book_id, chapter, verse)
);

CREATE INDEX IF NOT EXISTS idx_lxx_text_trgm ON lxx_verses USING GIN (text_normalized gin_trgm_ops);
CREATE INDEX IF NOT EXISTS idx_lxx_canon     ON lxx_verses (canon);

-- 5. STEPBible TVTMS Versification Map (Standard KJV/PT <-> LXX Brenton — CC BY 4.0)
CREATE TABLE IF NOT EXISTS versification_map (
    std_book_id     SMALLINT NOT NULL REFERENCES bible_books(book_id),
    std_chapter     SMALLINT NOT NULL,
    std_verse       SMALLINT NOT NULL,
    lxx_book_id     SMALLINT NOT NULL REFERENCES bible_books(book_id),
    lxx_chapter     SMALLINT NOT NULL,
    lxx_verse       SMALLINT NOT NULL,
    note            TEXT,
    PRIMARY KEY (std_book_id, std_chapter, std_verse, lxx_book_id, lxx_chapter, lxx_verse)
);

CREATE INDEX IF NOT EXISTS idx_vmap_lxx ON versification_map (lxx_book_id, lxx_chapter, lxx_verse);
