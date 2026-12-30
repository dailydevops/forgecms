-- Append-only audit log. seq is the append order. The rules turn updates and deletes into no-ops.
CREATE TABLE IF NOT EXISTS audit_entry (
    seq          bigint       GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    id           text         NOT NULL,
    ts           timestamptz  NOT NULL,
    subject_id   text         NULL,
    source       text         NOT NULL,
    action       text         NOT NULL,
    target_type  text         NOT NULL,
    target       text         NOT NULL,
    target_id    text         NULL,
    version      text         NULL
);

CREATE INDEX IF NOT EXISTS ix_audit_entry_ts ON audit_entry (ts);
CREATE OR REPLACE RULE audit_entry_no_update AS ON UPDATE TO audit_entry DO INSTEAD NOTHING;
CREATE OR REPLACE RULE audit_entry_no_delete AS ON DELETE TO audit_entry DO INSTEAD NOTHING
