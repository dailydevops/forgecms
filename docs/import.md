# Import

The import framework lets an operator bring content from an uploaded file into the site. The framework only provides the flow; the readers for concrete formats are importers registered by their own packages.

## The wizard

The admin page `/import` (menu entry **Import**) is visible to the Admin role only (right `ManageSettings`). Every other role gets the answer for an unknown address. The right is checked again before every run.

1. Choose an importer.
2. Upload one file. The file type must be one of the extensions of the importer (checked on the server, case-insensitive) and the file must not be larger than the upload limit (20 MiB by default, see below). The file name is shown to the operator and is never used as a path.
3. Optionally enter options, one `key=value` per line (for example `collection=blog`). At most 20 entries; keys of letters, digits, `.`, `-`, `_` up to 64 characters; values up to 256 characters without control characters.
4. Run the dry run. It lists every item with its status (`Created`, `Updated`, `Skipped`, `Failed`) and every problem with its severity. A dry run writes nothing.
5. Tick the confirmation and start the real run. It is offered only after a dry run of exactly the same file and options. The report then shows what was written.

Every real run that started writes one audit entry (action `Migrated`, target type `Migration`, source `Admin`) with the importer id and the counts, or `failed` or `cancelled` (for example when the page was left) instead of the counts; such a run may have written items already. A real migration does the same. The client file name is not written to the audit log.

A real run, and a real migration, also publishes the change events of the save commands, so that new items are searchable, caches are cleared and scheduled items are armed without a restart: after the writes the route index is refreshed once, then one event per new item follows, also when the run ends early. Each event writes its own audit entry (`Created`) besides the summary entry. A migration publishes for every target store.

## Upload limit

The host sets the largest file the wizard accepts:

```csharp
builder.Services.AddForgeCms(options => options.Import.MaxUploadBytes = 64L * 1024 * 1024);
```

The default is 20 MiB. Allowed are 1 byte to 100 MiB; any other value stops the start. The upload is held in memory, so raise it only as far as needed. An importer keeps its own lower limits (WordPress accepts a package of up to 64 MiB).

## Rules the framework enforces

- Existing items are never overwritten. An item whose path exists is `Skipped`: silently when it is identical (collection, title, body, draft flag, date, order and metadata), with a warning when it differs. A path that occurs twice in the source is imported once; the second occurrence is skipped with a warning.
- A dry run uses a sink that only records; it cannot write. Dry run and real run report the same items and problems.
- A failing item is `Failed` with a generic message. Exception text is never shown, because store exceptions can carry connection data.
- A new item is `Failed`, in the dry run too, when its path is not inside the folder of its configured collection or its front matter does not match the content type of the collection. A migration lists such an item, and any item or asset that cannot be copied, under the differences and continues. A store can still refuse an item for reasons of its own in the real run only.

## Writing an importer

An importer implements `IContentImporter` (Abstractions, `NetEvolve.ForgeCMS.Abstractions.Import`) and is registered on the builder:

```csharp
builder.AddImporter<MyImporter>();
```

- `Id`: stable, lower-case letters, digits and hyphens.
- `NameKey`: the display name. The built-in importers use resource keys that the admin translates (`Import.Markdown`, `Import.WordPress`); the wizard shows any other value as it is.
- `Extensions`: accepted file name extensions with the leading dot, for example `.zip`.
- `ImportAsync`: read `request.Source` defensively (it is untrusted, do not close it) and hand every item to `request.Sink.WriteAsync`. Report items that cannot be read with `Sink.Fail`, other findings with `Sink.AddProblem`. Return `Sink.CreateReport()`; the service uses the sink as the record, whatever the importer returns.

An importer needs no dry-run branch. It must never use `request.SourceName` or a name inside the source as a file system path.

Check every entry name of an archive with `ImportEntryName.IsSafe` and ignore the entry when it fails. It refuses empty names, names over 400 characters, a leading `/`, `\`, `:`, control characters and empty, `.` or `..` segments.

Without a registered importer the wizard shows an empty state.

## Markdown import (Jekyll and Hugo)

The package `NetEvolve.ForgeCMS.Import.Markdown` provides the importer `markdown`. Enable it with `builder.AddMarkdownImport();`. It accepts a `.zip` of a Jekyll or Hugo site (a single wrapping folder, as a repository download has, is removed).

- **Jekyll:** `_posts/YYYY-MM-DD-slug.md` becomes `posts/slug.md` with the date of the file name (a `date` in the front matter wins); `_drafts` become drafts; `_pages` and Markdown files in other plain folders or in the root become collection `pages`; any other `_name/` folder becomes the collection `name`. `_layouts`, `_includes`, `_data`, `_sass`, `_site`, `_plugins` and `README`-like root files are skipped.
- **Hugo:** `content/<section>/...` becomes the collection `<section>`; files directly in `content` become `pages`. `_index.md` is imported as an ordinary item. A leaf bundle `content/<section>/<name>/index.md` becomes `<section>/<name>.md`.
- **Front matter (YAML):** `title`, `date` (Hugo: `publishDate` as fallback), `draft`, `published: false` (draft), `slug`, `weight` (order), `tags`, `categories` (a string is split at spaces and commas); other fields are kept as metadata. `layout`, `id` and `owner` are ignored with a note. TOML front matter is not supported: the file is reported as `Failed`. A file with invalid front matter is `Failed`, the import goes on.
- **Not translated:** Liquid tags (`{% ... %}`) and shortcodes (`{{< ... >}}`, `{{% ... %}}`) stay verbatim in the body; each occurrence is a warning with file and line.
- **Assets:** images and other non-Markdown files are not imported by this importer (it does not use `WriteAssetAsync`); each is skipped with an info note.
- **Limits:** the archive is untrusted. More than 5000 entries, more than 100 MiB unpacked, or an unsafe entry name (see `ImportEntryName.IsSafe`; `\` is read as `/`) is reported as an error (the first two reject the import, an unsafe entry is skipped); a Markdown file over 5 MiB or not valid UTF-8 is `Failed`. Entry names are never used as file system paths.

## Assets

`IImportSink.WriteAssetAsync` hands a file to the framework (`ImportAsset`: asset path, content, media type). The sink writes it through `IAssetStore`, never overwrites an existing asset (the item is `Skipped` with a warning) and, in a dry run, only records it. Without a registered `IAssetStore` the file is skipped with a warning. Every new file passes the same [upload check](security.md#uploads-and-content-files-are-untrusted) as `SaveAsset`, in a dry run too (registered `IUploadScanner`s included): target below `media/`, size at most `Uploads.MaxBytes` (default 10 MB), only PNG, JPEG, GIF, WebP, AVIF and PDF with a matching signature. The stored media type is the one of the signature. A refused file is `Failed`. A store with a lower size limit of its own (for example `FlatFileOptions.MaxAssetBytes`) still refuses a file only in the real run. The path is the name of the item in the report.

## WordPress (`wordpress`)

Importer `wordpress` (package `NetEvolve.ForgeCMS.Import.WordPress`) reads a WordPress export (WXR). Upload a `.xml` file, or a `.zip` with the XML file and an optional `uploads/` (or `wp-content/uploads/`) folder.

- Safe XML: DTDs are prohibited, no resolver is set, entity expansion is capped at 1024 characters, the document at 64 million characters and the nesting at 32 levels. A malicious entity (billion laughs, external entity) or malformed XML is rejected: the report holds one error and no items.
- Package limits: 64 MiB source, 5000 entries, 32 MiB XML, 25 MiB per file, 128 MiB in total; a stored attachment is also limited by `Uploads.MaxBytes` (see [Assets](#assets)). The package is read in memory only; entries with an unsafe name (`..`, absolute, backslash) are ignored with a warning.
- Posts go to `posts/<slug>.md`, pages to `pages/<slug>.md`. The slug comes from `wp:post_name` (title or post id as fallback), reduced to `a-z`, `0-9` and `-`; a slug with `/`, `\` or `..` fails the item. Other post types are not imported (one note per type).
- `publish` is published; `draft`, `pending`, `private` and `future` become drafts with a warning; `trash`, `auto-draft` and `inherit` are not imported.
- Categories and tags become the front matter lists `categories` and `tags`. The author display name (from `wp:author`, never an email) becomes `author`. The date is `wp:post_date_gmt`, then `wp:post_date`, then `pubDate`.
- HTML becomes Markdown. `script`, `iframe`, `style`, `object`, `embed`, `form` and every unknown tag are dropped with their content (one warning per tag name and item); links keep only `http`, `https`, `mailto`, `tel` and relative targets. Image addresses in the text are not rewritten.
- Attachments become assets `media/uploads/<path below wp-content/uploads>`, served at `/media/uploads/...`, only for `.jpg`, `.jpeg`, `.png`, `.gif`, `.webp`, `.avif` and `.pdf`, and only when the file is inside the uploaded zip. A path segment with a leading dot is not valid. The importer never downloads anything; otherwise the report says `Media not included: <url>`.

Register it with `builder.AddImporter<WordPressImporter>();`.
