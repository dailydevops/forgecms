CREATE TABLE content_revision (
    seq              bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    id               text        NOT NULL UNIQUE,
    path             text        NOT NULL,
    created_at       timestamptz NOT NULL,
    author_id        text        NULL,
    item_id          uuid        NOT NULL,
    collection       text        NOT NULL,
    title            text        NOT NULL,
    date             timestamptz NULL,
    draft            boolean     NOT NULL,
    sort_order       integer     NULL,
    owner_id         text        NULL,
    metadata         jsonb       NOT NULL DEFAULT '{}'::jsonb,
    body             text        NOT NULL,
    version          text        NOT NULL
);

CREATE INDEX ix_content_revision_path ON content_revision (path, created_at DESC, seq DESC);
