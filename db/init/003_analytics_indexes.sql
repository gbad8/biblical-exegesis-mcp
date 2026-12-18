-- Biblical Exegesis MCP Server — Migration 003: Analytics Indexes
-- Lightweight B-Tree indexes for search_morphology, search_cooccurrences, vocabulary_stats, and diff_editions.
-- Safe and idempotent on existing PostgreSQL volumes (compatible with 1 GB RAM OCI E2.1.Micro).

CREATE INDEX IF NOT EXISTS idx_f35_tokens_morph ON f35_tokens (morph_code);
CREATE INDEX IF NOT EXISTS idx_nt_tokens_morph ON nt_tokens (morph_code);
CREATE INDEX IF NOT EXISTS idx_ot_tokens_morph ON ot_tokens (morph_code);

CREATE INDEX IF NOT EXISTS idx_f35_tokens_book_strong ON f35_tokens (book_id, base_strong_code);
CREATE INDEX IF NOT EXISTS idx_nt_tokens_book_strong ON nt_tokens (book_id, base_strong_code);
CREATE INDEX IF NOT EXISTS idx_ot_tokens_book_strong ON ot_tokens (book_id, base_strong_code);
