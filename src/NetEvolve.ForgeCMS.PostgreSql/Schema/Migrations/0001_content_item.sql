CREATE TABLE content_item (
    path        text        PRIMARY KEY,
    id          uuid        NOT NULL,
    collection  text        NOT NULL,
    title       text        NOT NULL,
    date        timestamptz NULL,
    draft       boolean     NOT NULL,
    sort_order  integer     NULL,
    owner_id    text        NULL,
    metadata    jsonb       NOT NULL DEFAULT '{}'::jsonb,
    body        text        NOT NULL,
    version     text        NOT NULL,
    -- Generated helpers for the folder rules of the content query.
    name        text        GENERATED ALWAYS AS (regexp_replace(path, '^.*/', '')) STORED,
    directory   text        GENERATED ALWAYS AS (
                    CASE WHEN position('/' IN path) = 0 THEN '' ELSE regexp_replace(path, '/[^/]*$', '') END
                ) STORED
);

CREATE INDEX ix_content_item_collection ON content_item (collection);
