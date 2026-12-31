# Import

The import framework lets an operator bring content from an uploaded file into the site. The framework only provides the flow; the readers for concrete formats are importers registered by their own packages.

## The wizard

The admin page `/import` (menu entry **Import**) is visible to the Admin role only (right `ManageSettings`). Every other role gets the answer for an unknown address. The right is checked again before every run.

1. Choose an importer.
2. Upload one file. The file type must be one of the extensions of the importer (checked on the server, case-insensitive) and the file must not be larger than 20 MiB. The file name is shown to the operator and is never used as a path.
3. Optionally enter options, one `key=value` per line (for example `collection=blog`). At most 20 entries; keys of letters, digits, `.`, `-`, `_` up to 64 characters; values up to 256 characters without control characters.
4. Run the dry run. It lists every item with its status (`Created`, `Updated`, `Skipped`, `Failed`) and every problem with its severity. A dry run writes nothing.
5. Tick the confirmation and start the real run. It is offered only after a dry run of exactly the same file and options. The report then shows what was written.

A real run writes one audit entry (action `Migrated`, target type `Migration`, source `Admin`) with the importer id and the counts. The client file name is not written to the audit log.

## Rules the framework enforces

- Existing items are never overwritten. An item whose path exists is `Skipped`: silently when it is identical (collection, title, body, draft flag, date, order and metadata), with a warning when it differs. A path that occurs twice in the source is imported once; the second occurrence is skipped with a warning.
- A dry run uses a sink that only records; it cannot write. Dry run and real run report the same items and problems.
- A failing item is `Failed` with a generic message. Exception text is never shown, because store exceptions can carry connection data.

## Writing an importer

An importer implements `IContentImporter` (Abstractions, `NetEvolve.ForgeCMS.Abstractions.Import`) and is registered on the builder:

```csharp
builder.AddImporter<MyImporter>();
```

- `Id`: stable, lower-case letters, digits and hyphens.
- `NameKey`: resource key of the display name; the wizard shows the key itself when no text is found.
- `Extensions`: accepted file name extensions with the leading dot, for example `.zip`.
- `ImportAsync`: read `request.Source` defensively (it is untrusted, do not close it) and hand every item to `request.Sink.WriteAsync`. Report items that cannot be read with `Sink.Fail`, other findings with `Sink.AddProblem`. Return `Sink.CreateReport()`; the service uses the sink as the record, whatever the importer returns.

An importer needs no dry-run branch. It must never use `request.SourceName` or a name inside the source as a file system path.

Without a registered importer the wizard shows an empty state.
