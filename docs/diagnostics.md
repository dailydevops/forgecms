# Diagnostics

Broken content never crashes the site and never stops the start (only an invalid `forgecms.yaml` does, and so does an invalid consent text file `texts/consent.<tag>.yaml`; both name the file and position in the error, see [Site configuration](site-configuration.md#texts-per-language)). Instead the stores and the renderer report a **diagnostic**: a warning with a stable code, the file, optionally line and column, and a message. Problems found while scanning the content are also written to the application log as warnings.

## Where to read them

- **Admin.** The Diagnostics screen (`<prefix>/diagnostics`) lists all current entries, 50 per page, with the severity, the code, the file, the position and the message (in German built from the code and its arguments, see [Arguments of the codes](#arguments-of-the-codes); English when a text is not known). A file that is a stored content item gets a link to its editor. When more entries exist than the limits allow, the screen shows how many were dropped. See [Admin](admin.md).
- **Code.** `IContentDiagnostics.GetEntries(sourcePath = null)` returns a snapshot ordered by path, code and line; `DroppedCount` tells how many entries did not fit.
- **Log.** The stores log a warning for each problem they find (for example `Content problem InvalidFrontMatter in 'pages/broken.md' (line 3, column 1): ...`).

Limits: at most 200 entries per source file and 5,000 in total. Every text is cleaned (no control characters), cut at 500 characters, and shown as plain text, never as markup. Diagnostics are internal data; nothing serves them over HTTP.

## Severity

Entries of stored content are `Warning`. Only the draft check of the admin also reports `Error` (an invalid or colliding permalink), which blocks saving.

## Codes

| Code | Reported when | Effect |
| --- | --- | --- |
| `InvalidFrontMatter` | The front matter is invalid YAML, not closed, or a typed key has the wrong type. Line and column are given. | The file is skipped (all of its keys, not only the broken one). A value with a colon followed by a space, such as `description: About us: a sample`, must be quoted. |
| `IgnoredFile` | A file lost against a higher ranked file for the same address (`a/b/index.md` over `a/b.md` over a section overview) or an `_index.md` lost against a page. | The loser is not served. |
| `DuplicateRoute` | Several files claim one address (same slug in a `{slug}` collection, or two collections with the same address). | None of them is served at that address. |
| `InvalidPermalink` | A `permalink` breaks the rules in [Content](content.md#permalinks). | The permalink is ignored; the page stays at its derived address. |
| `PermalinkCollision` | A permalink or the new address of a moved file collides with another address. | The address answers `404`; the pages are not moved. |
| `InvalidAlias` | An `aliases` value or item breaks the rules in [Content](content.md#aliases), or a limit (32 per page, 10,000 in total) is exceeded. | The value is ignored; the page stays reachable. |
| `InvalidPublishAt` | A `publishAt` is not a valid ISO 8601 date or time (see [Scheduled publishing](content.md#scheduled-publishing)). The draft check of the admin reports it as a warning before saving. | The page stays hidden like a draft. |
| `ReviewStatusContradiction` | A page has `status: review` but `draft: false` (see [Review step](content.md#review-step)). Raised by the flat-file index; the draft check does not report it. | The page is published; the status is ignored. |
| `AliasCollision` | An alias equals an existing address, or several pages claim the same alias. | An alias equal to an existing address is dropped; an alias claimed by several pages answers `404`. |
| `AssetNotMoved` | A page-local file cannot follow the permalink of its page. | The file is not served. |
| `UnknownLanguage` | With a language list: a file name suffix (`about.fr.md`) or a folder above a collection folder (`fr/pages/about.md`) looks like a language marker but names no configured language. | The file is served as before; the suffix stays part of the name, the folder is not a collection folder. |
| `ConflictingLanguage` | A file has a language suffix and lies in a language folder of another language. | The file is ignored. |
| `LanguagePrefixCollision` | An address of the default language (derived, permalink or alias) starts with the prefix of another language. | The address is not served in the default language. |
| `RobotsRuleInvalid` | A user agent or a rule that a plugin handed to the core for [`/robots.txt`](documents.md#robotstxt) is not valid (user agent: 1 to 64 characters from `A-Za-z0-9._*-`; path: 1 to 200 printable ASCII characters, starting with `/` or `*`, no `#`; kind: Allow or Disallow). `SourcePath` is `/robots.txt`; the entry names the plugin and the reason (one entry per plugin and reason). Replaced with every build of the document, so it goes when the plugin is fixed; the log carries one summary warning. | The entry is left out of the document; the rest is served. |
| `RobotsRulesTruncated` | Plugins contributed more groups or rules than a limit of the [robots.txt](documents.md#robotstxt) allows: 20 groups, 50 rules per group, 100 rules in total. `SourcePath` is `/robots.txt`; the entry names the limit that was hit (one entry per limit). | The surplus (in merge order) is left out of the document. |
| `RobotsFileHidden` | The web root of the host holds a `robots.txt` file. The web server delivers it before the core sees the request, so the [core document](documents.md#robotstxt) is dead. Checked once at start (a file added later is not seen). `SourcePath` is the file; the log carries the same warning. | The file is served; the core document is not, and the static export skips it. |
| `SeoImageInvalid` | The [SEO plugin](plugins.md#first-party-plugin-seo) left an image out of the head: its `DefaultImage` option, or the image of a page, is not a usable address (absolute `http`/`https`, or site-relative with one leading `/`, no query, fragment or dot segment, at most 500 characters). Owner `plugin.seo`, no file; the entry names the value or the page title (one entry per value or page, at most 100). Collected while pages render (an entry is added the first time a page or value is seen), and gone after a restart with the value fixed. | The image is left out of the head (no `og:image`, no `twitter:card` image, no JSON-LD image); the page renders. |
| `SymbolicLink` | A symbolic link below the content root. | It is ignored. |
| `MissingFolder` | The `folder` of a collection does not exist. | The collection is empty. |
| `Unreadable` | A file exists but cannot be read. | The last known entry is kept, if there is one. |
| `InvalidPath` | A file name is not a valid content path. | The file is skipped. |
| `BrokenInternalLink` | A Markdown link, or an `a[href]` / `link[href]` of raw HTML that is rendered, to an address of the site resolves to no page. A link to a draft is not broken. | None; the link is rendered as written. |
| `BrokenAssetReference` | An image or a link to a file resolves to no asset; in raw HTML that is rendered: `img`, `source`, `video`, `audio` references, and `a` / `link` references below `/media/`. | None. |
| `RouteIndexRefreshFailed` | A save, delete or review command wrote the file, but the route index could not be refreshed afterwards; the file is named. | The change is saved, the command succeeds and publishes its event, and the route index keeps its old state: the site shows the change only after the next successful build of the route index. The entry disappears after any later successful build (file watcher pass, scheduled re-evaluation, refresh by another command) and after the next successful refresh of the same file. |
| `LinkCheckLimit` | The link check stopped early for one page, once per page: the Markdown is longer than 1,048,576 characters (`bodyCut`, the text after that is not checked) or the page has more than 5,000 links and references (`linkLimit`, the rest are not checked). | The links that were checked are reported as usual; the rest are not looked at. |
| `UnknownDirective` | A directive is not registered (reported when the page is rendered). | Rendered as text. |
| `UnknownSlot` | The `slot` of a page or the `defaultSlot` of a collection is not `PageLayout` or `PostLayout` (reported when the page is rendered). | `PageLayout` is used. |
| `DirectiveLimit` | A page exceeds the directive limits (reported when the page is rendered). | The rest is rendered as text. |
| `InvalidShowToc` | `showToc` of a page or post is not `true` or `false` (reported when the page is rendered). | The page has no table of contents. |
| `InvalidSeries` | `series` of a post is not a text of 1 to 100 characters, or `seriesOrder` is not an integer (reported when the page is rendered). | The post is in no series; the page is unaffected. |
| `ReadingAidsLimitExceeded` | A [reading aid](content.md#reading-aids) hit a limit (reported when the page is rendered): the collection has more than 5,000 posts in the language of the page (`collection`), or the table of contents has more than 100 entries (`toc`). | No series navigation and no previous/next link for `collection`; the table of contents is cut to its first 100 entries for `toc`. |
| `InvalidTerm` | A `tags` or `categories` value is not a text or a list of texts, an entry is not a text, is empty after the address form is built (no letter or digit, for example only combining marks), or is longer than 64 characters. The file is named. | The entry (or the whole value) is ignored; the rest of the page is unaffected. |
| `TermSpellingCollision` | Two spellings of a tag or category give the same address (`C#` and `C`; not `DotNet` and `dotnet`, which differ only in case). Both files and both spellings are named. | The spellings are merged into one term; its name is the spelling of the first file in sorted order. |
| `TermLimitExceeded` | A page has more than 50 tags or 50 categories, or the site has more than 5,000 distinct tags or categories. The file is named. | The entries beyond the limit are ignored. |
| `TermAddressCollision` | Real content lies at the address of a term page (`/tags/dotnet/`) or an overview (`/tags/`). The file of the real content is named. | The content wins; that term address is not served, listed or exported. |
| `InvalidAuthorProfile` | A file in the folder `authors` is not usable as an author profile: its name gives no identifier or it is not directly in the folder, `name` is missing or longer than 100 characters, another file already has the identifier (the first file in ordinal order of the paths wins), or `bio` (1,000 characters) or `avatar` (a site-relative address of at most 500 characters) is not valid. The file is named. | A profile without identifier or name, and a second file with the same identifier, are ignored; an invalid `bio` or `avatar` is left out of the profile. |
| `InvalidAuthor` | The `authors` value of a page is not a text or a list of texts, an entry is not a text, or it is not an identifier (the slug form, at most 64 characters). The file is named. | The entry (or the whole value) is ignored; the page stays visible. |
| `UnknownAuthor` | The `authors` of a page name an identifier that has no published profile. The file is named. | The entry is ignored; the page stays visible. |
| `InvalidAuthorLink` | A link of a profile is not a list entry with a `title` (at most 100 characters) and a `url` that is an absolute `http` or `https` address of at most 500 characters without user information (`mailto:` and every other scheme are not allowed), or the profile has more than 10 links. The file is named. | The link is ignored; the rest of the profile is published. |
| `AuthorLimitExceeded` | A page names more than 10 authors, or the site has more than 1,000 author profiles (per language). The file is named. | The entries beyond the limit are ignored. |
| `AuthorAddressCollision` | Real content lies at the address of an author page (`/authors/jane-doe/`) or of the overview (`/authors/`). The file of the real content is named. | The content wins; that author address is not served, listed or exported. |
| `InvalidOwner` | The `owner` of a content file is not a valid subject identifier (empty, longer than 256 characters, a control or white-space character, or not text). | The item reads as having no owner (only an actor who may edit all content can change it). The entry is replaced when the file is read again, so it appears once per file. |
| `BrokenExternalLink` | The optional [external link check](#the-external-link-check) found that an external link of published content answers `404` or `410`. | None. |
| `UnreachableExternalLink` | The external link check could not reach a link in two consecutive runs (network error, time-out, TLS failure, `5xx`, too many redirects, a redirect loop or a redirect from `https` to `http`). | None. |
| `BlockedExternalLink` | The external link check never requests the link: user information, an IP address as host, a port other than 80 and 443, a host that resolves to a non-public address, or a redirect to such a target. The message names a fixed reason. | None. |
| `DocumentShadowed` | Published content (a page, a page-local file, an alias, an overview, or a tag or category page or overview) lies at the address of a [document](documents.md) and hides it. `SourcePath` is the file (or the address); the message names the address. It is reported by the same pass as the link codes, after every index rebuild, replaced as a whole, so it disappears when the content does. The document of a [plugin](plugins.md) also carries the argument `plugin` (its name); the admin then uses the row of the same `kind` with the suffix `.plugin` (a text that names the plugin), which the core never sends as a `kind` itself. | The content is served; the document is not. |
| `InvalidCompanion` | A `.meta.json` companion of an asset is too large, not valid JSON, or has no `contentType` string. The companion is named. | The companion is ignored; the type comes from the extension. The entry is replaced with every asset scan, so it disappears when the companion is fixed or deleted. |
| `DisallowedMediaType` | A companion names a media type that is not on the allow-list. The companion is named. | The companion is ignored. The entry is replaced with every asset scan, so it disappears when the companion is fixed or deleted. |
| `AuditWriteFailed` | An [audit](audit.md) entry could not be written (file system error). `SourcePath` is the month file. The entry's non-sensitive fields are in the application log as an error. The entry is replaced by the next successful write, so it disappears when writing works again. | The change itself succeeded; only the audit entry is missing. |
| `MetricsFileDamaged` | A monthly [metrics](metrics.md) file was damaged and set aside as `metrics-YYYY-MM.json.damaged-<time>`; counting continues from empty. `SourcePath` is `metrics-YYYY-MM.json`; one entry per month that has a set-aside file (owner `metrics.store`). The entry names the file and a reason word, never a count, address or content. It exists as long as a set-aside file of that month exists: it is evaluated at start, after a file is set aside and after the retention deletes old months, so it survives a restart and disappears when the file is removed. | The counters of the damaged month are not recovered; counting goes on. |
| `SitemapTruncated` | The site has more than 50,000 addresses, the most one [sitemap](documents.md#feeds-and-sitemap) may hold. `SourcePath` is `/sitemap.xml`. The entry is replaced with every build of the sitemap, so it disappears when the site is small enough again; the log carries the same warning. | `/sitemap.xml` lists the first 50,000 addresses in its fixed order; the rest is left out. |
| `SearchShadowed` | Published content (a page, a page-local file, an alias, an overview, or a tag or category page or overview) lies at the address of the [search page](search.md#the-search-page). `SourcePath` is the file (or the address); the message names the address and the file. The entry disappears when the content does. | The content is served; the search is off at that address. |
| `SearchLimitExceeded` | A published item exceeds a limit of the [search index](search.md): the index already holds 50,000 documents (`documents`, the item is not searchable), the text is longer than 262,144 characters (`body`), the title longer than 512 (`title`), a tag longer than 64 (`tag`) or there are more than 50 tags (`tags`); in these cases the beginning is searchable. `SourcePath` is the file; no search text is part of the entry. | The item is searchable as far as the limit allows (not at all for `documents`). The entry is replaced with every build of the index and every update of the item, so it disappears when the item is within the limits again or is removed. |
| `SearchIndexingFailed` | A published item could not be read or parsed for the search index. `SourcePath` is the file; no search text is part of the entry. | The item is skipped and is not searchable; the site and the rest of the index are not affected. The entry disappears as soon as the item is indexed again (it was saved, or the index was rebuilt) or is removed. |

## Codes of plugins

A plugin that reports problems brings its own codes, documented here. Its entries have the English `Message` and named arguments. A plugin that declares its codes with `AddDiagnosticTexts` (see [Diagnostic texts of a plugin](plugins.md#diagnostic-texts-of-a-plugin)) ships the texts in its own resources, and the admin shows them in its language; for a code without a declared text the admin shows the English message. The owner of the entries is named below.

| Code | Owner | Reported when | Arguments | Effect |
| --- | --- | --- | --- | --- |
| `GitHubRepositoryNotAllowed` | `plugin.github` | A `::github` directive names a repository that is not on the allow-list of the host (or is not a valid `owner/name`). No file and no line: a directive does not know its source file. | `name` | Only the name is shown; nothing is fetched. |
| `GitHubFetchFailed` | `plugin.github` | The figures of an allow-listed repository could not be fetched after the retries of the [GitHub plugin](plugins.md#github-plugin). No file and no line. The entry disappears with the next successful fetch. | `name` | The last known figures stay; without any, only the name is shown. |
| `NuGetPackageNotListed` | `nuget.directive` | A `::nuget` directive names a package that is not on the list given to `AddNuGet`, or an id that is not a valid package id. At most 100 names are kept; each is reported once until the process stops. No file and no line. | `package` | The name is shown as a link without figures (an invalid id shows nothing); nothing is fetched. |
| `NuGetFetchFailed` | `nuget.fetch` | The figures of a listed package could not be fetched, also not by the retries after 1, 5 and 15 minutes. No file and no line. The entry is replaced after every round and disappears when the fetch works again. | `package` | The last known figures stay; without any, only the name link is shown. |

## Arguments of the codes

Every entry carries its English `Message` and, additionally, named **arguments** (`ContentDiagnosticEntry.Arguments`, a `ContentDiagnosticArguments`). The admin builds the German text from the code and the arguments; a consumer that does not know the code, the `kind` or a value shows the `Message`. Foreign stores and plugins that give no arguments therefore keep working with English texts.

- **Bounds.** At most 6 arguments per entry; a name has 1 to 32 ASCII letters or digits and starts with a letter; a value is cut at 200 characters; control, format (including right-to-left override), line and paragraph separator characters and unpaired surrogates are replaced by `?`. The bounds are applied once, where the arguments are created, and the collector copies them.
- **Plain data.** A value comes from content (file names, link targets, front matter) and is only ever substituted into a localized text and output encoded. It is never used as a format string and never as a resource key.
- **`kind`.** Variants of one code are told apart by the value `kind`, not by new codes. A row without a kind is the only variant.
- **`reason`.** A nested reason is a stable key (table below); the admin replaces it by its localized text.
- **`detail`.** The text of a system error (for example an `IOException`) stays untranslated and is shown as it is.
- **Contract.** Adding an argument is additive; renaming or removing one, or changing the meaning of a `kind` or `reason` key, is a breaking change. A test requires, for every code in `ContentDiagnosticCodes`, a row here and an English and a German text with the same placeholders; a plugin that adds codes declares them with their argument names and brings its own English and German texts in its resources (key `Diag.{Code}`, placeholders `{argumentName}` for the declared arguments only, no `kind`, no `reason` mapping). A plugin never replaces the text of a core code: the admin looks at the table of the core first and asks the plugin texts only for a code without a core row. The test for the first-party plugins requires, for every declared code, an English and a German text with the same placeholders and a row in the table of the plugin codes above.
- **Where the draft check gets them.** `PermalinkValidation.Arguments`, `AddressCollision.Arguments` and `UnmovedFile.ReasonCode` (route index) carry the same arguments (kinds `draft` and `draftFile`) and reason keys. `LookupWarning.Arguments` (flat-file lookup) carries them for the stored-content entries. `file` values of the lookup warnings are relative to the collection folder, as in the English message.

| Code | Kind | Arguments |
| --- | --- | --- |
| `InvalidFrontMatter` |  | `file`, `detail` |
| `IgnoredFile` | `page` | `file`, `winner`, `route` |
| `IgnoredFile` | `overview` | `file`, `winner`, `route` |
| `DuplicateRoute` | `files` | `route`, `files` |
| `DuplicateRoute` | `collections` | `route`, `files` |
| `DuplicateRoute` | `draft` | `address` |
| `InvalidPermalink` | `ignored` | `file`, `value`, `reason` |
| `InvalidPermalink` | `draft` | `reason` |
| `PermalinkCollision` | `stored` | `address`, `files` |
| `PermalinkCollision` | `draft` | `address` |
| `PermalinkCollision` | `draftFile` | `file`, `address` |
| `InvalidAlias` | `value` | `file`, `value`, `reason` |
| `InvalidAlias` | `limit` | `file`, `limit` |
| `InvalidAlias` | `total` | `file`, `count`, `limit` |
| `InvalidPublishAt` | `stored` | `file`, `value` |
| `InvalidPublishAt` | `draft` | `file`, `value` |
| `ReviewStatusContradiction` |  | `file` |
| `AliasCollision` | `existing` | `alias`, `file` |
| `AliasCollision` | `several` | `alias`, `files` |
| `UnknownLanguage` | `suffix` | `file`, `marker` |
| `UnknownLanguage` | `folder` | `file`, `marker` |
| `ConflictingLanguage` |  | `file`, `suffix`, `folder` |
| `LanguagePrefixCollision` |  | `file`, `address`, `prefix` |
| `RobotsRuleInvalid` |  | `plugin`, `reason` |
| `RobotsRulesTruncated` |  | `limit` |
| `RobotsFileHidden` |  | `file`, `address` |
| `SeoImageInvalid` | `default` | `value` |
| `SeoImageInvalid` | `page` | `page` |
| `AssetNotMoved` | `stored` | `file`, `permalink`, `reason` |
| `AssetNotMoved` | `draft` | `file`, `permalink`, `reason` |
| `SymbolicLink` | `ignored` | `file` |
| `SymbolicLink` | `blocked` | `file`, `detail` |
| `MissingFolder` |  | `file` |
| `Unreadable` |  | `file`, `detail` |
| `InvalidPath` |  | `file` |
| `BrokenInternalLink` | `link` | `reason`, `target`, `line` |
| `BrokenInternalLink` | `a` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `link` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `image` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `a` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `img` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `source` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `video` | `reason`, `target`, `line` |
| `BrokenAssetReference` | `audio` | `reason`, `target`, `line` |
| `RouteIndexRefreshFailed` |  | `file`, `detail` |
| `LinkCheckLimit` |  | `reason` |
| `UnknownDirective` |  | `name`, `line` |
| `UnknownSlot` | `page` | `slot` |
| `UnknownSlot` | `collection` | `slot` |
| `DirectiveLimit` |  | `maxDepth`, `maxDirectives` |
| `InvalidTerm` | `notTextOrList` | `key` |
| `InvalidTerm` | `invalidEntry` | `key`, `value`, `limit` |
| `InvalidTerm` | `notText` | `key` |
| `TermLimitExceeded` | `item` | `key`, `limit` |
| `TermLimitExceeded` | `site` | `key`, `limit`, `name` |
| `TermSpellingCollision` |  | `key`, `first`, `firstFile`, `second`, `secondFile`, `address` |
| `TermAddressCollision` |  | `address` |
| `InvalidAuthorProfile` | `identifier` | `file` |
| `InvalidAuthorProfile` | `name` | `limit` |
| `InvalidAuthorProfile` | `field` | `key` |
| `InvalidAuthorProfile` | `duplicate` | `id` |
| `InvalidAuthor` | `notTextOrList` | `key` |
| `InvalidAuthor` | `invalidEntry` | `value`, `limit` |
| `InvalidAuthor` | `notText` | `key` |
| `UnknownAuthor` |  | `id` |
| `InvalidAuthorLink` | `shape` | `key` |
| `InvalidAuthorLink` | `limit` | `limit` |
| `InvalidAuthorLink` | `title` | `limit` |
| `InvalidAuthorLink` | `url` | `value` |
| `AuthorLimitExceeded` | `item` | `limit` |
| `AuthorLimitExceeded` | `site` | `limit` |
| `AuthorAddressCollision` |  | `address` |
| `InvalidOwner` |  | `file` |
| `BrokenExternalLink` |  | `link`, `status`, `line` |
| `UnreachableExternalLink` | `status` | `link`, `status`, `line` |
| `UnreachableExternalLink` | `plain` | `link`, `line` |
| `BlockedExternalLink` |  | `link`, `reason`, `line` |
| `DocumentShadowed` | `file` | `address`, `file` |
| `DocumentShadowed` | `alias` | `address`, `target` |
| `DocumentShadowed` | `overview` | `address`, `name` |
| `DocumentShadowed` | `term` | `address` |
| `DocumentShadowed` | `file.plugin` | `address`, `plugin`, `file` |
| `DocumentShadowed` | `alias.plugin` | `address`, `plugin`, `target` |
| `DocumentShadowed` | `overview.plugin` | `address`, `plugin`, `name` |
| `DocumentShadowed` | `term.plugin` | `address`, `plugin` |
| `InvalidCompanion` | `tooLarge` | `file`, `limit` |
| `InvalidCompanion` | `unreadable` | `file`, `detail` |
| `InvalidCompanion` | `noContentType` | `file` |
| `DisallowedMediaType` |  | `file`, `mediaType` |
| `AuditWriteFailed` |  | `file` |
| `MetricsFileDamaged` |  | `file`, `reason` |
| `SitemapTruncated` |  | `limit` |
| `SearchShadowed` |  | `address`, `file` |
| `SearchLimitExceeded` | `documents` | `file`, `limit` |
| `SearchLimitExceeded` | `body` | `file`, `limit` |
| `SearchLimitExceeded` | `title` | `file`, `limit` |
| `SearchLimitExceeded` | `tag` | `file`, `limit` |
| `SearchLimitExceeded` | `tags` | `file`, `limit` |
| `SearchIndexingFailed` |  | `file` |
| `InvalidShowToc` |  | `file` |
| `InvalidSeries` | `name` | `file`, `limit` |
| `InvalidSeries` | `order` | `file` |
| `ReadingAidsLimitExceeded` | `collection` | `collection`, `limit` |
| `ReadingAidsLimitExceeded` | `toc` | `file`, `limit` |

Texts of `BrokenInternalLink`, `BrokenAssetReference`, `UnknownDirective` and the external link codes contain the `line` of the content; an entry without a line shows the English message.

Reason keys:

| Key | Meaning |
| --- | --- |
| `notString` | A permalink or alias value is not a string. |
| `tooLong` | A permalink is longer than 2,048 characters. |
| `noLeadingSlash` | A permalink does not start with `/`. |
| `invalidUnicode` | A permalink is not valid Unicode. |
| `forbiddenCharacter` | A permalink contains a backslash, `?`, `#`, or a control, format or white-space character. |
| `percentEscape` | A permalink contains a percent-encoded sequence. |
| `emptySegment` | A permalink has an empty segment or more than one trailing slash. |
| `dotSegment` | A permalink has a `.` or `..` segment. |
| `reserved` | A permalink lies below a reserved prefix. |
| `notStringOrList` | The `aliases` value is neither a string nor a list of strings. |
| `invalidTarget` | A link target is not a valid internal target. |
| `noPage` | An internal link does not resolve to a page. |
| `noAsset` | An image or file link does not resolve to an asset. |
| `invalid` | An external link is not a valid web address. |
| `userInfo` | An external link contains user information. |
| `ipLiteral` | The host of an external link is an IP address. |
| `port` | An external link uses a port other than 80 and 443. |
| `address` | The host of an external link resolves to a non-public address. |
| `redirect` | A redirect of an external link leads to a target that is not allowed. |
| `bodyCut` | The Markdown of a page is longer than 1,048,576 characters; the link check read only the beginning. |
| `linkLimit` | A page has more than 5,000 links and references; the link check stopped there. |
| `robotsAgent` | The user agent of a plugin's robots.txt group is not 1 to 64 characters from `A-Za-z0-9._*-`. |
| `robotsPath` | The path of a plugin's robots.txt rule is not 1 to 200 printable ASCII characters that start with `/` or `*` and contain no `#`. |
| `robotsKind` | The kind of a plugin's robots.txt rule is neither Allow nor Disallow. |

The link codes come from a background pass that runs after every rebuild of the index. It parses the Markdown of all pages, drafts included, and looks the targets up in the route index and the asset store. It never requests a URL itself: external links (`http`, `mailto`, any scheme) are only classified and, for published pages, handed to the optional external link check below. At most 1,048,576 characters of Markdown and 5,000 links and references per page are examined; when a page reaches one of these limits, one `LinkCheckLimit` entry says so.

### Raw HTML

Raw HTML is part of the link check **when the renderer outputs it** (`ForgeCmsOptions.DisableHtml` is `false`, the default). With `DisableHtml = true` raw HTML is text on the page and nothing in it is a reference. Only this fixed list counts: `img` (`src`, `srcset`), `a` (`href`), `source` (`src`, `srcset`), `video` (`src`, `poster`), `audio` (`src`) and `link` (`href`); `srcset` is split into its candidates. `script`, `iframe`, `object`, `embed`, `form`, `style` and event attributes are not looked at. Targets resolve by the rules of Markdown links; `data:`, `javascript:` and other external values are skipped and never requested. A broken target is reported as `BrokenAssetReference` or `BrokenInternalLink` with the element name as `kind` and the line where the tag starts. Raw HTML references share the 5,000 per page with the Markdown links, and one attribute value is read to at most 2,048 characters (a longer value is reported as not a valid target).

The scan is a small tolerant reader, one forward pass over the text of HTML blocks and inlines, without a package and without a regular expression; it never fails and runs in linear time. It finds nothing in code spans and fenced code. Known gaps: values written with character references (`&#x2F;`) are not decoded, attributes built by script are not seen, and the error recovery of browsers for malformed markup is only approximated (the first of a repeated attribute wins, an unclosed quote runs to the end of the block). The link check reads Markdown with the same settings as the renderer (advanced extensions, raw HTML as configured), so a link that only an extension produces is checked as well. Existing sites can therefore get new warnings after an update.

Warnings that depend on rendering (`UnknownDirective`, `UnknownSlot`, `DirectiveLimit`, `InvalidShowToc`, `InvalidSeries`, `ReadingAidsLimitExceeded`) appear once the page has been rendered, and are replaced by the next rendering of the page.

## Which content uses an asset

The same pass records which content uses which file, so `IAssetUsage.FindAsync(asset, limit, ct)` is a lookup: no scan and no store access per call. The map is built per pass and swapped in at its end; a failed pass keeps the previous map.

- What counts is exactly what the link check evaluates: Markdown links and images and, when raw HTML is rendered, the references of raw HTML (see [Raw HTML](#raw-html)), with absolute, relative, percent-encoded and page-local targets. The key is the file that was found (for example `media/logo.png` or `pages/docs/guide/pic.png`). A target that resolves to nothing is not a use. An alias or a moved address resolves to a redirect and is not followed, so it records no use.
- Not found: references in raw HTML that the scan does not see (character references, script-built attributes), front matter and directives; with `DisableHtml = true` raw HTML is text and never a use. Case-insensitive file systems: references that differ only in case are not verified. These are limits; a delete dialog should say so.
- The answer lists the content paths ordered by path (ordinal), drafts included, at most `limit` (1 to 100, otherwise `ArgumentOutOfRangeException`). `HasMore` says more exist. An unknown asset gives an empty list.
- Bounds of one pass: 100 paths per asset (the smallest by path are kept, `HasMore` is set), 50,000 pairs and 10,000 assets in total. When a total bound is reached, or a page could not be read, the answer is `Incomplete`.
- `Status`: `Current`, `Stale` (a change is not evaluated yet or a pass runs), `Incomplete`, `NotReady` (no pass has finished since the start). Only `Current` with an empty list means unused; in every other case the caller must warn.
- The service does no authorization; the caller decides who may ask. Without a registered implementation the usage is unknown.

## The external link check

An optional background service that requests the external `http` and `https` links of **published** content and reports the broken ones. **It is off by default.** Set `ForgeCmsOptions.ExternalLinkCheck.Enabled = true` to turn it on. The service is always registered as a regular hosted service but inert: while the switch is off it does nothing at all, so no HTTP client is created, no host name is resolved, no socket is opened, no timer runs and nothing is reported. When on, it starts with the host without delaying or failing the start, waits for the first hand-over of links from the internal pass, and stops with the host: running requests and timers are cancelled. A hand-over before the start is checked at the start; one after the stop is ignored. The static export (`--export`) does not start hosted services, so no request is made there. Links in drafts are never requested. Which addresses are requested cannot be changed by any option, see [Security](security.md#the-external-link-check).

```csharp
builder.Services.AddForgeCms(o =>
{
    o.ExternalLinkCheck.Enabled = true;
    o.ExternalLinkCheck.Interval = TimeSpan.FromHours(12);
});
```

| Option | Default | Range | Meaning |
| --- | --- | --- | --- |
| `Enabled` | `false` | | Turns the check on. |
| `Interval` | 24 h | 1 h to 7 d | Time between two runs. The first run starts when the internal link pass has delivered the links. |
| `RequestTimeout` | 10 s | 1 to 60 s | Limit of one hop (the `HEAD` and the fallback `GET` to one address). A whole link has 20 s, connecting and name resolution 5 s. |
| `MaxConcurrency` | 4 | 1 to 16 | Links checked at the same time. |
| `MinHostInterval` | 1 s | 0.25 to 60 s | Minimum time between two requests to one host. |
| `MaxLinksPerRun` | 1000 | 1 to 10,000 | Distinct links checked per run, least recently checked first; cached links and links beyond the 50 of their host do not count. |
| `SuccessCacheDuration` | 24 h | 1 min to 30 d | A working link is not requested again for this long. |
| `FailureCacheDuration` | 1 h | 1 min to 30 d | A failed link is not requested again for this long. |

A value outside its range is clamped and a warning is logged when the host starts; the values are read once.

How it works:

- **Requests.** `HEAD` first; when that is neither a success nor a redirect, one `GET` for the first byte (`Range: bytes=0-0`). Only the status code is used, the body is never read. Redirects are followed by hand, at most 5, and never from `https` to `http`. Every hop passes all rules again. The request carries no cookies, no credentials and no `Referer`; the user agent is `ForgeCMS-LinkCheck/1.0 (+https://github.com/dailydevops/forgecms)`. TLS certificates are always validated. HTTP/1.1 and HTTP/2 only.
- **Limits.** One request per distinct URL and run, at most 50 requests per host and run. An answer with `Retry-After` of up to 60 seconds is waited for before the next request to that host; a throttling answer (`429`, `503`) without it, or with more, skips the rest of that host for the run. A link that the limit or a skipped host leaves without its request keeps its previous result and check time and comes first in a later run.
- **What is reported.** `404` and `410` at once (`BrokenExternalLink`). A network error, time-out, TLS failure, other `5xx`, too many redirects, a loop or a downgrade after two consecutive failed runs (`UnreachableExternalLink`). Other `4xx` and throttling are not reported. A link the rules never request is reported as `BlockedExternalLink`.
- **Messages** show scheme, host and path (no user information, query or fragment), a fixed text and the status code. Nothing of the foreign answer (reason phrase, headers, body), no resolved address and no redirect target is ever shown or logged.
- **Cache.** Results are kept in memory and bounded, so a restart forgets them (including the count of failed runs). The check owns at most 1,000 diagnostic entries; the rest is counted in the dropped count, so external links cannot crowd out other diagnostics.

## The draft check

`IContentDraftCheck.CheckAsync(path, markdown, permalink, ct)` checks one draft with the same rules, without storing anything and without a request leaving the process. The admin runs it on save. It additionally reports as `Error` that the address of the file by its name alone, or an address its page-local files would get under the permalink, is already claimed by another item, and as `Warning` (`AssetNotMoved`) each page-local file that could not follow the permalink and would not be served. The check runs against the index as it is now: a link to a page that is created at the same moment counts as broken.
