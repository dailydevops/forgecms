-- Deletes stay no-ops, except for the role that owns the table in a transaction that sets forgecms.audit_delete to 'on'
-- (retention and erasure). That role could drop the rule anyway, so nobody gains a right. Updates stay no-ops.
CREATE OR REPLACE RULE audit_entry_no_delete AS ON DELETE TO audit_entry
    WHERE NOT (
        coalesce(current_setting('forgecms.audit_delete', true), '') = 'on'
        AND pg_has_role((SELECT relowner FROM pg_class WHERE oid = 'audit_entry'::regclass), 'USAGE')
    )
    DO INSTEAD NOTHING
