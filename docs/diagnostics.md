# Diagnostics

Broken content never crashes the site and never stops the start (only an invalid `forgecms.yaml` does). Instead the stores and the renderer report a **diagnostic**: a warning with a stable code, the file, optionally line and column, and a message. Problems found while scanning the content are also written to the application log as warnings.

## Where to read them

- **Admin.** The Diagnostics screen (`<prefix>/diagnostics`) lists all current entries, 50 per page, with the severity, the code, the file, the position and the message. A file that is a stored content item gets a link to its editor. When more entries exist than the limits allow, the screen shows how many were dropped. See [Admin](admin.md).
- **Code.** `IContentDiagnostics.GetEntries(sourcePath = null)` returns a snapshot ordered by path, code and line; `DroppedCount` tells how many entries did not fit.
- **Log.** The stores log a warning for each problem they find (for example `Content problem InvalidFrontMatter in 'pages/broken.md' (line 3, column 1): ...`).

Limits: at most 200 entries per source file and 5,000 in total. Every text is cleaned (no control characters), cut at 500 characters, and shown as plain text, never as markup. Diagnostics are internal data; nothing serves them over HTTP.

## Severity

Entries of stored content are `Warning`. Only the draft check of the admin also reports `Error` (an invalid or colliding permalink), which blocks saving.

## Codes

| Code | Reported when | Effect |
| --- | --- | --- |
| `InvalidFrontMatter` | The front matter is invalid YAML, not closed, or a typed key has the wrong type. Line and column are given. | The file is skipped. |
| `IgnoredFile` | A file lost against a higher ranked file for the same address (`a/b/index.md` over `a/b.md` over a section overview) or an `_index.md` lost against a page. | The loser is not served. |
| `DuplicateRoute` | Several files claim one address (same slug in a `{slug}` collection, or two collections with the same address). | None of them is served at that address. |
| `InvalidPermalink` | A `permalink` breaks the rules in [Content](content.md#permalinks). | The permalink is ignored; the page stays at its derived address. |
| `PermalinkCollision` | A permalink or the new address of a moved file collides with another address. | The address answers `404`; the pages are not moved. |
| `AssetNotMoved` | A page-local file cannot follow the permalink of its page. | The file is not served. |
| `SymbolicLink` | A symbolic link below the content root. | It is ignored. |
| `MissingFolder` | The `folder` of a collection does not exist. | The collection is empty. |
| `Unreadable` | A file exists but cannot be read. | The last known entry is kept, if there is one. |
| `InvalidPath` | A file name is not a valid content path. | The file is skipped. |
| `BrokenInternalLink` | A Markdown link to an address of the site resolves to no page. A link to a draft is not broken. | None; the link is rendered as written. |
| `BrokenAssetReference` | An image or a link to a file resolves to no asset. | None. |
| `UnknownDirective` | A directive is not registered (reported when the page is rendered). | Rendered as text. |
| `UnknownSlot` | The `slot` of a page or the `defaultSlot` of a collection is not `PageLayout` or `PostLayout` (reported when the page is rendered). | `PageLayout` is used. |
| `DirectiveLimit` | A page exceeds the directive limits (reported when the page is rendered). | The rest is rendered as text. |
| `InvalidTerm` | A `tags` or `categories` value is not a text or a list of texts, an entry is not a text, is empty after the address form is built (no letter or digit), or is longer than 64 characters. The file is named. | The entry (or the whole value) is ignored; the rest of the page is unaffected. |
| `TermSpellingCollision` | Two spellings of a tag or category give the same address (`C#` and `C`; not `DotNet` and `dotnet`, which differ only in case). Both files and both spellings are named. | The spellings are merged into one term; its name is the spelling of the first file in sorted order. |
| `TermLimitExceeded` | A page has more than 50 tags or 50 categories, or the site has more than 5,000 distinct tags or categories. The file is named. | The entries beyond the limit are ignored. |
| `TermAddressCollision` | Real content lies at the address of a term page (`/tags/dotnet/`) or an overview (`/tags/`). The file of the real content is named. | The content wins; that term address is not served, listed or exported. |
| `InvalidCompanion` | A `.meta.json` companion of an asset is too large, not valid JSON, or has no `contentType` string. | The companion is ignored; the type comes from the extension. |
| `DisallowedMediaType` | A companion names a media type that is not on the allow-list. | The companion is ignored. |

The link codes come from a background pass that runs after every rebuild of the index. It parses the Markdown of all pages, drafts included, and looks the targets up in the route index and the asset store. It never requests a URL: external links (`http`, `mailto`, any scheme) are only classified. At most 1,048,576 characters of Markdown and 5,000 links per page are examined.

Warnings that depend on rendering (`UnknownDirective`, `UnknownSlot`, `DirectiveLimit`) appear once the page has been rendered, and are replaced by the next rendering of the page.

## The draft check

`IContentDraftCheck.CheckAsync(path, markdown, permalink, ct)` checks one draft with the same rules, without storing anything and without a request leaving the process. The admin runs it on save. It additionally reports as `Error` that the address of the file by its name alone, or an address its page-local files would get under the permalink, is already claimed by another item, and as `Warning` (`AssetNotMoved`) each page-local file that could not follow the permalink and would not be served. The check runs against the index as it is now: a link to a page that is created at the same moment counts as broken.
