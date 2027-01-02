# Audit log

The core writes one audit entry for every successful change of content or assets and for every change of `forgecms.yaml` that the file watcher reports. A settings section saved through `ISiteSettings.SaveAsync` also writes one entry of type `Settings`: with the acting user and the source `Admin` when the caller names the actor (the admin settings page does), otherwise without a user and with the source `FileSystem`. The file watcher of the flat-file store does not report that write a second time. Saving a crop in the admin crop editor writes an entry too: action `Updated`, type `Asset`, target `<path> (crop <placement>)`, no version. The default store keeps them in files. The entry and the events are described in [Host API](host-api.md#audit-log-iauditstore); this page is about the file store.

## Configuration

```csharp
builder.Services.Configure<ForgeCmsOptions>(o =>
{
    o.Audit.DataDirectory = "/var/lib/mysite/audit"; // mandatory for the default file store
    o.Audit.RetentionMonths = 24;                    // optional, default: keep everything
});
```

- **`Audit.DataDirectory` is mandatory for the file store.** The host does not start without it, and the message says so. A registered store of the host (such as the PostgreSQL one) needs none.
- The directory must not be, contain or lie inside the content root, the web root (`wwwroot`), the application directory, the [static on demand](static-on-demand.md) directory or a directory of a store, and it must not be or be reached through a symbolic link or junction. The same check as for the [export](static-export.md) is used. The export and static on demand use the same check against the audit directory, so a target inside it, above it or the directory itself is refused. No route serves it.
- It is created when missing; on Unix with mode `0700`, files with `0600` (owner only). On Windows the permissions of the parent apply: put the directory where only the account of the host can write.
- `Audit.RetentionMonths` (1 to 1200): month files older than the current month minus this number are deleted when the host starts and when a new month begins. Only whole month files named like the store's own files are ever deleted. Without the option nothing is deleted. The option applies to the file store; the PostgreSQL store takes its retention in the constructor and has its own erasure path, see [PostgreSQL stores](../src/NetEvolve.ForgeCMS.PostgreSql/README.md#retention) and [erasing audit entries](../src/NetEvolve.ForgeCMS.PostgreSql/README.md#erasing-audit-entries).

## Format

JSON Lines, UTF-8, one record per line, append only. One file per month, named after the time of writing: `audit-2031-05.jsonl`. A file that would exceed 64 MiB continues in `audit-2031-05.1.jsonl`, `audit-2031-05.2.jsonl`, and so on.

```json
{"id":"...","ts":"2031-05-06T07:08:09.0000000+00:00","sub":"user-1","src":"Admin","act":"Updated","type":"Content","target":"docs/a.md","tid":"...","ver":"..."}
```

Fields: time (UTC), the technical subject id (missing for changes from the file system), source, action, target type, path, target id and version. Never an IP address, a name, an e-mail address or content. Text is escaped by the JSON writer, so a hostile path cannot break a record or add a line.

## Reading

`ReadAsync` returns one bounded page (at most 200 entries) newest first. It reads the newest files from their end and stops once it has the page; one call looks at no more than about 256 MiB (then `HasMore` is `true`). A line that is not valid JSON, not a valid entry, longer than 64 KiB or cut off by a crash is skipped, counted and reported as one warning in the application log per read. A record after a cut-off line starts on a new line.

## Reading in the admin

The Admin role can read the entries on the page `/audit`, see [Admin](admin.md#audit-view). Lines the store skips are not shown there.

## When a write fails

A change never fails because its audit entry could not be written (disk full, no permission, directory removed). The store then
- logs an error with the non-sensitive fields of the entry (id, time, source, action, target type, path, target id, version; not the subject id), and
- reports the diagnostic `AuditWriteFailed` (see [Diagnostics](diagnostics.md)) that the admin diagnostics page shows until a later write succeeds.

The entry itself is lost except for the log line.

## Limits you should know

- **No tamper protection** beyond append only and file permissions. Whoever can write to the directory can change or remove entries. There is no hash chain.
- One host process writes a directory. Do not share it between hosts.
- **The subject id is pseudonymous personal data.** Whoever holds the identity provider's user list can link it to a person. To erase a person: stop the host (or work on closed month files), remove the lines with that `sub` value from the month files, for example `grep -v '"sub":"<id>"' file > file.new`, replace the files and keep their owner-only permissions; or delete the month files if the retention allows. Entries from the file system carry no subject. For the PostgreSQL store see [erasing audit entries](../src/NetEvolve.ForgeCMS.PostgreSql/README.md#erasing-audit-entries).
