-- The full-text search index: one row per document, the weighted tsvector (A title, B tags, C body) is built on write.
-- Title and body are stored as bytea because the plain text may hold a NUL character that text cannot store.
CREATE TABLE IF NOT EXISTS search_document (
    path        text COLLATE "C" PRIMARY KEY,
    title       bytea       NOT NULL,
    body        bytea       NOT NULL,
    date        timestamptz NULL,
    tsv         tsvector    NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_search_document_tsv ON search_document USING gin (tsv)
