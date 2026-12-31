-- The typed site settings, one jsonb object per section (ISiteSettingsStore).
CREATE TABLE IF NOT EXISTS site_settings_section (
    section     text        PRIMARY KEY CHECK (char_length(section) BETWEEN 1 AND 200),
    payload     jsonb       NOT NULL CHECK (jsonb_typeof(payload) = 'object'),
    updated_at  timestamptz NOT NULL DEFAULT now()
)
