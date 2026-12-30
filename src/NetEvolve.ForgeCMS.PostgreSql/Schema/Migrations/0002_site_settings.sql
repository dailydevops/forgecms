-- The site configuration (site settings and collections) as one jsonb document in a single row.
CREATE TABLE IF NOT EXISTS site_settings (
    id          smallint    PRIMARY KEY CHECK (id = 1),
    settings    jsonb       NOT NULL,
    updated_at  timestamptz NOT NULL DEFAULT now()
)
