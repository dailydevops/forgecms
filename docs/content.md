# Content

Content is a folder tree of Markdown files below the content root. This page describes how files become addresses (page lookup), what front matter ForgeCMS reads, how permalinks, overviews and paging work, and how files that are not Markdown are served.

The sample content in [`samples/ForgeCMS.Sample/content`](../samples/ForgeCMS.Sample/content) uses most of these rules.

## Files and folders

```text
content/
  forgecms.yaml            site and collections, see site-configuration.md
  pages/                   a collection (folder: pages)
    index.md               the start page: /
    about.md               /about
    docs/
      _index.md            the section file of /docs/ (title, intro text, cascade)
      configuration.md     /docs/configuration
      getting-started/
        index.md           /docs/getting-started/
        diagram.png        page-local file: /docs/getting-started/diagram.png
  posts/                   a collection (folder: posts)
    2026/
      2026-12-01-hello-forgecms.md      /posts/hello-forgecms
  media/                   global assets: /media/...
```

- A file is part of a collection when it lies below the `folder` of that collection. A folder that is the root of another collection belongs to that other collection.
- A name that starts with a dot is ignored, and so is every file below a folder that starts with a dot. A file whose name starts with `_` is ignored too, except `_index.md`.
- Files and folders are read as UTF-8. The extension for pages is `.md`.
- Symbolic links below the content root are not followed. They are ignored and reported (`SymbolicLink`). The content root itself may be a link; it is resolved once at start.

## Page lookup

The `urlPattern` of the collection turns a file into an address. The pattern has one placeholder.

### `{path}` collections

The placeholder is replaced by the path of the file below the collection folder, without `.md`.

| File below the collection folder | Address (pattern `/{path}`) | Canonical form |
| --- | --- | --- |
| `index.md` | `/` | `/` |
| `about.md` | `/about` | `/about` |
| `docs/index.md` | `/docs` | `/docs/` |
| `docs/guide.md` | `/docs/guide` | `/docs/guide` |
| `docs/guide/index.md` | `/docs/guide` | `/docs/guide/` |
| `docs/_index.md`, no page at `/docs` | overview of `/docs` | `/docs/` |

With a longer pattern such as `/handbook/{path}` the address is prefixed: `about.md` becomes `/handbook/about`.

### `{slug}` collections

The placeholder is replaced by the slug of the file name. Folders are not part of the address, so you can group files by year.

- The slug is the file name without `.md` and without a leading date `YYYY-MM-DD-`. `posts/2026/2026-12-01-hello-forgecms.md` has the slug `hello-forgecms`.
- For `<slug-folder>/index.md` the slug is the name of the folder (`posts/launch/index.md` is `launch`).
- The collection has exactly one overview, at the collection root (`/posts/` for the pattern `/posts/{slug}`).
- When several files have the same slug, **none** of them is served at that address (see [Conflicts](#conflicts)).

### Precedence of files for one address

When several files claim one address in a `{path}` collection, one wins and the others are ignored with a warning (`IgnoredFile`):

1. `a/b/index.md`
2. `a/b.md`
3. the generated overview of a section (an `_index.md` or an automatic overview)

So with both `docs.md` and `docs/index.md`, the file `docs/index.md` serves `/docs/` and `docs.md` is ignored. A page file at an address also wins against the `_index.md` of that folder.

### Trailing slash

Everything that is a folder ends with exactly one slash: a page from an `index.md`, and every overview. A page from a single file and a page-local file have no trailing slash. The file decides the form, a permalink does not change it.

The other form answers `301` with the canonical address: `/docs` redirects to `/docs/`, `/about/` redirects to `/about`. Trailing slashes that do not belong to the address are cut: `/about//` also answers `301` to `/about`. An address that matches nothing, with or without slashes, answers `404`.

### Reserved addresses

These prefixes are never rendered as pages: `/media`, `/_framework`, `/_content`, `/_blazor` and `/_forgecms`, plus the prefixes in `ForgeCmsOptions.ReservedPrefixes`. They are compared per segment and without regard to case. The host's prefixes are read once when the host starts; a later change has no effect. A permalink at or below a reserved prefix is invalid, see [Permalinks](#permalinks). See [Host API and options](host-api.md#forgecmsoptions).

A request path is only looked at when it starts with exactly one `/`, is at most 2048 characters long and has no control character and no backslash. Everything else answers `404`.

## Sections and overviews

An overview lists the pages of a folder. Overviews are generated; you do not need a file for them.

- For a `{path}` collection, every folder that contains a published page has an overview at its address, up to the collection root. It lists the pages directly in the folder plus the `index.md` page of each folder one level below.
- For a `{slug}` collection, the root is the only overview and lists every page of the collection.
- An `_index.md` in the folder gives the overview its title (front matter `title`) and an introduction (its Markdown body, shown above the list). Without it the title is derived from the folder name (`getting-started` becomes `Getting started`; for the collection root the collection name is used as written).
- Only publicly listed items are listed: a page that is not a draft and has a public address. Draft pages (their own `draft` flag or a `cascade` from a section above; a page that sets `draft: false` itself is listed) and pages without a public address (for example because of a [conflict](#conflicts)) are left out and do not create an overview. A section file (`_index.md`) is never an item. A page with a permalink is listed.
- The overview is rendered with the `PostList` slot and each entry with the `PostCard` slot. The card shows the title, the date and the `summary` front matter value.

### `listed`: links to overviews

`listed` in `forgecms.yaml` adds a link to the overview of the collection to the `header`, `footer` and/or `sidebar` navigation. The link text is the title of the overview. A collection that serves nothing at its overview address gets no link.

### Paging

Overviews are always paged. The page size is `pageSize` (default 20, maximum 100) and the order is `sort` (default `order asc`).

Only publicly listed items count (see [Sections and overviews](#sections-and-overviews)). Items that are hidden, by a draft flag, a cascade or a conflict, take no place on a page and are not part of the page count: every page except the last shows `pageSize` entries, there is no empty page, and the page count and the pager links do not reveal that hidden items exist. The [static export](static-export.md) writes exactly the overview pages the site serves.

The route index decides what is listed, not the core: it returns the paths of the listed items of one page and the number of listed items over all pages (`IContentRouteIndex.GetListedItemsAsync`). The core loads only the items of the requested page. After a concurrent change (an item deleted or hidden while the index has not caught up) a page can be shorter than `pageSize` until the next index build; the total is the one the index gave.

| `paging` | Page 2 of `/posts/` | Notes |
| --- | --- | --- |
| `path` (default) | `/posts/page/2` | The word `page` is `pagingSegment`. |
| `query` | `/posts/?page=2` | Only the parameter name `page`. |

Page 1 is the overview address itself; `/posts/page/1` and `?page=1` answer `301` to it. A page number that is zero, has a leading zero or sign, is not a number, or lies beyond the last page (counted over the listed items only) answers `404`. The pager links use `rel="prev"` and `rel="next"`.

## Tags and categories

The front matter keys `tags` and `categories` group content. Each is a list of texts (`tags: [dotnet, Web API]`) or one text, which counts as one term (`categories: News`, not split at commas). Any other shape, and any entry that is not a text, is ignored with an `InvalidTerm` warning that names the file.

Tags and categories are site-wide: they come from every collection, and a term page shows the items of all collections. ForgeCMS serves them at fixed addresses. All of them end with a slash; the form without it answers `301` to the form with it.

| Address | Shows |
| --- | --- |
| `/tags/` and `/categories/` | The overview: every term with its number of items. Not paged. Served only when at least one term has a page. |
| `/tags/<slug>/` and `/categories/<slug>/` | The published items with that term, newest first, items without a date last, then by title. |
| `/tags/<slug>/page/2/` | The following pages, 10 items per page (`ForgeCmsOptions.TermPageSize`, 1 to 100). `page/1/` answers `301` to the term page; a page beyond the last, a number with a leading zero or sign, or a word other than `page` answers `404`. |

The words `tags` and `categories` are not reserved: a page of yours at one of these addresses wins (see below).

**Address form (slug).** The text is normalized to Unicode form KC, lower-cased with the invariant culture, every run of characters that are not letters or digits becomes one `-`, and `-` at either end is removed: `Web API` becomes `web-api`, `Ärger` becomes `ärger`. Combining marks that belong to a letter (Unicode categories Mn and Mc, such as the vowel signs of Devanagari and Thai) are kept, so such terms give a complete address; control and format characters (including bidirectional controls) are removed like any other separator, and a mark without a letter or digit before it counts as a separator. A term of only combining marks has no letter or digit and is therefore ignored as below. An entry is ignored with `InvalidTerm` when it is longer than 64 characters, when the result is empty, or when the result is longer than 64 characters (some characters grow under normalization). The address form of a term is its identity: spellings with the same form are one term. The display name is the spelling in the first file in the ordinal order of the paths; `TermSpellingCollision` is reported only when spellings differ in more than case, and names both files and spellings.

**Limits.** At most 50 tags and 50 categories per page and 5,000 distinct tags and 5,000 distinct categories per site; the rest is ignored with `TermLimitExceeded`.

**What is listed.** Exactly the items an overview lists (see [Sections and overviews](#sections-and-overviews)): published, with a public address, from any collection. The index applies the same rule to both, so a draft, an item hidden by a cascade and an item whose address is claimed twice are neither listed nor counted. A term that only such items carry has no page (`404`, indistinguishable from an unknown term) and is missing from the overview. A page that shows a post (`PostModel.Tags`, `PostModel.Categories`) lists only the terms that have a page; a rejected term, or one whose address real content owns, has no entry.

**Real content wins.** When a content item already lives at a term address (for example `tags/dotnet.md`, or an automatic section overview of a folder `tags/`), that item is served, the term address is dropped (the term is not listed in the overview or counted) and `TermAddressCollision` names the file.

**Caching and export.** A change to any content clears every cached term page and overview. The [static export](static-export.md) writes the overviews, the term pages and their following pages.

The lists are read from the front matter of the item itself, not from a `cascade`. The default component of the overview is described in [Templates](templates.md#tags-and-categories).

## Languages

Languages come from `forgecms.yaml` only ([`site.languages`, `site.missingTranslation`](site-configuration.md#site)); every error in them stops the start with file and line. Turning languages on is an opt-in change: once `de` is configured, an existing `about.de.md` becomes the German version of `/about`.

> The language rules are implemented by the flat-file store and route index; the in-memory index of the contract suite follows the same rules. The core decides what a visitor sees for a missing translation (`MissingTranslationMode`); the index itself never falls back.

A site with a language list of at least two entries (`SiteConfiguration.Languages`, at most 20, each a tag such as `de` or `en-US`) serves one set of addresses per language. A list with one entry, or none, is a single-language site: nothing below applies and no file is looked at for a language.

- **Which language a file has.** Two storage forms, both give the same address. A suffix: `about.de.md`, `index.de.md`, `_index.de.md` (the last dotted part of the name). A language folder directly above the collection folder: `de/pages/about.md`. A file without either belongs to the default language. A marker counts only when it equals a configured language, ignoring case (`about.en-us.md` is `en-US`). Two files that end up as the same page of the same language (for example `about.de.md` and `about.DE.md`) are a duplicate route and neither is served. A file with a suffix and a folder of the same language is fine; of different languages it is ignored with a warning (`ConflictingLanguage`).
- **Addresses.** The default language has no prefix. Every other language uses its tag in lower case as the first segment: `/de/about`, the root is `/de/` (`/de` redirects), `pt-BR` uses `/pt-br/`. Permalinks and aliases are language-relative; the prefix is added automatically. Files of different languages never collide. Paging addresses, overviews and term pages carry the prefix too (`/de/posts/`, `/de/tags/<slug>/`).
- **Everything is per language.** Overviews list the files of their language only, a section file (`_index.md`, `cascade`) applies to pages of its own language only, tags and categories exist per language. Page-local files of a folder page are served in every language that has a page in that folder (`/docs/guide/pic.png` and `/de/docs/guide/pic.png`); a file in a language folder belongs to that language only.
- **The index never falls back.** A missing translation is not found at the prefixed address. Serving the default page there (`MissingTranslationMode.Fallback`) is the decision of the core, which asks `GetLanguageVersionsAsync` for the versions of a page, drafts flagged. A language switcher and `hreflang` list only versions that are not drafts.

### Serving languages

The core serves the addresses of the index and decides what a visitor gets where a language has nothing to serve. None of this applies to a site with one language: its addresses, cache keys, stored files and HTML stay as they were.

- **Prefix.** Only the exact, lower-case prefix of a configured language other than the default selects a language. `/DE/about`, `/xx/about` and `/en/about` (the prefix of the default language itself) answer 404, like any unknown address; the trailing slash follows the usual rule.
- **Fallback (`site.missingTranslation: fallback`, the default).** Where a language has no published page at an address, the published page of the default language is served at the prefixed address: `/de/contact` shows `/contact`. Its `lang` is the default language and its canonical link points to the unprefixed address; it is no `hreflang` alternate. Page-local files of that page (`/de/docs/guide/pic.png`) are served under the prefix too, only while the default page is public. A translation under another address (its own permalink) is not replaced by the fallback: the prefixed default address answers 404 (or the redirect the index gives for the translation's derived address). Overviews, term pages, aliases and the root overview of a language have no fallback.
- **Draft translations.** A draft translation counts as missing for visitors: the answer (status, headers, body) is the one for a missing translation, in both modes. A signed-in request that may preview the draft sees the draft, as before.
- **Not found (`site.missingTranslation: notFound`).** A missing translation answers 404; nothing of the default language is served under a prefix.
- **Menus** follow the language of the address and leave out entries that serve nothing in that language; a 404 page under a prefix uses the menus of that language. A fallback page shows the menus of the language of its address and the content of the default language.
- **Language switcher and `hreflang`.** On pages with at least two published language versions the page model carries a `LanguageSwitcherModel` and, in `Head`, the canonical address, one `hreflang` alternate per published version and `x-default` for the default version when it is public. Drafts and fallback pages are never named. On a fallback page the default language is marked as current. Overviews and term pages carry no switcher.
- **Caching.** Page cache keys and stored files (static on demand) carry the language and a fallback marker on multilingual sites only: the same path under another prefix never shares an entry, and a fallback page is stored at its prefixed address. Changing a page of a collection clears the pages of that collection, which cover their translations in the switcher.

The default theme renders the switcher below the header (`DefaultLanguageSwitcher`, only with two or more entries) and the canonical and alternate links in the `<head>`; a theme of your own reads `SiteLayoutModel.LanguageSwitcher` and `SiteLayoutModel.Head`.
- **The prefix belongs to its language.** An address of the default language below the prefix of another language (a file `de.md`, a permalink `/de/x`, an alias `/de/alt`) is not served and is reported (`LanguagePrefixCollision`); the draft check reports such a permalink before saving. No collection folder may start with a language prefix (`SiteConfiguration` rejects it).
- **Names that look like languages.** With a language list, a suffix or folder in the form of a language tag that names no configured language (`jquery.min.md`, `fr/pages/about.md`) is reported (`UnknownLanguage`); the suffix stays part of the name and the folder is not a collection folder.

## Front matter

A Markdown file may start with a YAML block between two lines that contain only `---`. The first line of the file must be the opening `---`. A byte order mark is accepted. Without front matter the whole file is the body.

```markdown
---
title: Hello ForgeCMS
date: 2026-12-01
summary: The first post of the sample site.
---
Welcome to the blog.
```

| Key | Type | Meaning | Invalid value |
| --- | --- | --- | --- |
| `title` | text | The page title. Without it, a title is derived from the file name (for `index.md` from the folder name). | A list or mapping: `'title' must be a single value.` |
| `date` | date or date-time | Publication date, shown by the default `PostLayout` and used by `sort: date`. A value without offset is read as UTC. | `'date' must be a date or a date with time.` |
| `order` | integer | Manual position for `sort: order`. | `'order' must be an integer.` |
| `draft` | `true` or `false` | A draft is not published. | `'draft' must be true or false.` (`yes` is rejected) |
| `id` | GUID | A stable identifier. | `'id' must be a GUID.` |
| `summary` | text | The text of the card in overviews and the summary of the entry in the [feeds](documents.md#feeds-and-sitemap) (plain text, at most 500 characters there). Not used when it is not text. | none |
| `updated` | date or date-time | The last change, written as `lastmod` in the [sitemap](documents.md#feeds-and-sitemap) and as `HeadModel.Modified` for the document head. Without a valid value the `date` is used for the sitemap and `Modified` is empty; without both there is no `lastmod`. A value without offset is read as UTC. | Ignored silently; the `date` is used for the sitemap. |
| `description` | text | The description for the document head (`HeadModel.Description`, used by a plugin for the meta description and Open Graph). Without it the `summary` is used, otherwise there is none; nothing is derived from the body. Trimmed, whitespace collapsed, control characters removed, at most 300 characters (cut at a text element boundary), no markup is interpreted. In an `_index.md` it describes the overview. | Ignored silently (the `summary` is used). |
| `image` | text | The image of the page for the document head (`HeadModel.Image`): a site-relative path starting with `/` (not `//`, no backslash, query, fragment, percent sign, whitespace or dot segment) or an absolute `http`/`https` address without user information, at most 500 characters. There is no default image and no image is taken from the body. | Ignored silently. |
| `permalink` | text | Moves the page to another address, see [Permalinks](#permalinks). | Ignored with a warning (`InvalidPermalink`). |
| `aliases` | text or list of text | Old addresses of the page that answer `301` to its current address, see [Aliases](#aliases). | The value or the item is ignored with a warning (`InvalidAlias`). |
| `publishAt` | date or date-time (ISO 8601) | The page becomes visible at that instant, see [Scheduled publishing](#scheduled-publishing). Only with `draft: false`, only from the page's own front matter. | The page stays hidden like a draft; a warning (`InvalidPublishAt`) names file and value. |
| `status` | `review` | With `draft: true`: the page is in review, see [Review step](#review-step). Any other value is ordinary metadata. | With `draft: false` the page is published and a warning (`ReviewStatusContradiction`) names the file. |
| `slot` | `PageLayout` or `PostLayout` | The layout slot of this page; overrides `defaultSlot`. | Another value: `PageLayout` is used and `UnknownSlot` is reported. |
| `tags` | list of texts or one text | The tags of the page, see [Tags and categories](#tags-and-categories). | Ignored with a warning (`InvalidTerm`). |
| `categories` | list of texts or one text | The categories of the page. | Ignored with a warning (`InvalidTerm`). |
| `owner` | text | The stable subject identifier of the signed-in user who owns the item. Set by the server when the item is created through a command, kept on every update; read as `ContentItem.OwnerId`, not part of the metadata. A value that is empty, longer than 256 characters, contains a control or white-space character or is not text reads as no owner, and a warning with the file (code `InvalidOwner`, see [Diagnostics](diagnostics.md)) is reported. | Reads as no owner. |
| `authors` | | The authors of a post: a list of profile identifiers (see [Authors](#authors)). An actor without the permission to edit all content cannot set it. | |
| `showToc` | `true` or `false` | Asks for a table of contents on a page or post, see [Reading aids](#reading-aids). Inheritable through `cascade`. | A warning (`InvalidShowToc`); no table of contents. |
| `series` | text, 1 to 100 characters | The name of the series a post belongs to, see [Reading aids](#reading-aids). | A warning (`InvalidSeries`); the post is in no series. |
| `seriesOrder` | integer | The position of a post in its series. | A warning (`InvalidSeries`); the post is in no series. |
| `cascade` | mapping | Only in `_index.md`: values that apply to every page below, see [Cascade](#cascade). | |

Every other key is kept in the metadata of the item (available to your code through `IContentStore`, `ContentItem.Metadata`). The core and the default theme do not interpret it; for example `subtitle` has no effect.

An existing free-text `author: Jane Doe` is ordinary metadata and is never read as an owner; such a file counts as content without owner (it can only be edited by an actor who may edit all content). Actors without that permission cannot set `cascade`, `slot`, `permalink`, `publishAt`, `owner`, `author` or `authors`, see [Security](security.md#permissions-in-commands).

A value that is empty (`title:`) counts as not set. A file with invalid front matter is skipped, see [Broken files](#broken-files).

### Content id

Every item has a `ContentId`: the `id` from the front matter when present, otherwise a GUID derived from the content path (a name-based hash). A derived id changes when the file is moved or renamed; set `id` to keep it. The id is used for cache tags and fragment keys.

### Cascade

An `_index.md` can pass values to all pages below its folder with `cascade`:

```yaml
---
title: Documentation
cascade:
  draft: true
---
```

The nearest `_index.md` wins over a farther one, and a value in the page's own front matter wins over a cascaded one: with the cascade above, a page that sets `draft: false` itself is published and every other page below the folder is a draft. The page lookup applies `draft` and `slot` from the cascaded values. `permalink` is never inherited. Other keys travel with the route but the core does not use them.

## Drafts

A page with `draft: true` is published nowhere. For every request the draft answers like an address that does not exist (`404` with the not-found page), also its page-local files and the redirects to it. Only a request that the registered `IPreviewAuthorizer` permits sees the draft, rendered with a preview notice and with `Cache-Control: no-store, private`. The admin registers an authorizer that allows exactly the requests that satisfy the admin policy. See [Admin](admin.md) and [Security](security.md).

Drafts are not listed in overviews, not exported ([Static export](static-export.md)) and do not create overviews.

## Scheduled publishing

`publishAt` publishes a page at a given instant. The value is ISO 8601: a date (`2027-03-01`, meaning 00:00 UTC) or a date with time (`2027-03-01T09:30`, `2027-03-01T09:30:15`, with fractional seconds), each with an optional offset (`Z`, `+02:00`). Without an offset the value is UTC. The value is at most 64 characters long.

- **Only with `draft: false`.** A page with `draft: true` stays a draft, whatever `publishAt` says; so does a page whose section cascades `draft: true` (the page's own `draft: false` wins over the cascade, as always).
- **Only from the page itself.** `publishAt` is read from the front matter of the page, never from a `cascade`; it travels to no other page.
- **Before the instant** the page behaves like a draft everywhere: `404` for the public, in no overview or term list, not exported, and its page-local files and aliases too. A request that `IPreviewAuthorizer` permits sees it as a draft. At and after the instant it is published.
- **Invalid values.** A value that is not valid hides the page like a draft and is reported (`InvalidPublishAt`, with file and value); the draft check of the admin reports it before saving.
- **No manual invalidation.** The route index reads no clock. A background service of the core (`TimeProvider`) names the instant: it evaluates once at start (so a page that came due while the host was down is published at start), then sleeps until the next due instant, at most 24 hours at a time, and wakes no timer while nothing is scheduled. For every page that became visible, or is hidden again because the clock went back, it raises the existing `ContentChanged` event (kind `Updated`, no subject), so the page cache, the static pages, the documents and the term pages follow. A failed evaluation is logged and repeated after 30 seconds; it never stops the host. A change of a file on disk (hand edit, git pull) is evaluated against the current time of the host when the file watcher rebuilds the index.
- **Cost of the shortcut.** Every evaluation rebuilds the route table (unchanged files are not parsed again) and every `ContentChanged` triggers one, because a change may have scheduled a page.
- **Static export** is a snapshot: it contains what is due at the moment of the export.
- **Who may schedule.** `publishAt` is one of the keys an actor without the right to edit all content cannot set: an Author cannot schedule, an Editor and an Admin can (see [Security](security.md#permissions-in-commands)).
- **Audit.** A scheduled publication appears in the audit log as a change without a subject (see [Security](security.md#audit-log)).

## Review step

With `publishing: review: true` in [`forgecms.yaml`](site-configuration.md#publishing) an actor without the right to edit all content (an Author) cannot publish; an Editor or Admin approves. Without the switch (the default) nothing changes.

- **State.** "In review" is `draft: true` plus `status: review`. Such an item is a draft in every respect: the public never sees it (no page, listing, term page, feed, sitemap or export).
- **Four commands** (each with the path and the version the caller last saw; a stale version is a `ContentConflictException`; each checks its right in the handler and publishes `ContentChanged` with the subject, so the audit log names the actor):

  | Command | Right | What it does |
  | --- | --- | --- |
  | `SubmitContentForReview` | `EditOwn`, own item | Sets `status: review` on an own draft that is not in review yet. |
  | `WithdrawContentFromReview` | `EditOwn`, own item | Removes `status`; the item stays a draft. |
  | `ApproveContent` | `Publish` | Publishes: `draft: false`, `status` removed. With `PublishAt` in the future it also writes `publishAt` (UTC, to the second), see [Scheduled publishing](#scheduled-publishing); a value that is not in the future publishes at once. |
  | `RejectContent` | `EditAny` | Removes `status`; the item stays a draft. |

- **A save cannot skip the review.** With the step on, `SaveContent` by an actor without `EditAny` is refused when the item sets `status` (any value), `draft: false` or `publishAt`, and when the stored item is in review (the Author can only withdraw it). An Editor or Admin publishes directly with a save, also their own items; a save by them keeps `status: review` of an item in review (also when the caller leaves it out); only approve or reject end the review.
- **Step switched off.** Submit and withdraw are refused. Approve and reject still work on items that carry `status: review`, so items left in review can be finished.
- **Invalid transitions** throw `InvalidReviewTransitionException` (fixed message, no request data): approve or reject of an item that is not in review; submit of an item that is already in review or not a draft; withdraw of an item that is not in review; submit or withdraw with the step off. A missing item is `ContentNotFoundException` for approve and reject; submit and withdraw answer `PermissionDeniedException` for an item that is missing or not the own one, without telling which.
- **Hand-edited contradiction.** `status: review` with `draft: false` publishes the page; the flat-file index reports `ReviewStatusContradiction` with the file (no line).
- The display of items in review in the admin is a separate work package.

## Permalinks

`permalink` in the front matter of a page moves it to a chosen address. The value is untrusted input and becomes a redirect target, so only a plain site-relative path is accepted.

A valid permalink:

- is text of at most 2048 characters that starts with exactly one `/`;
- has at most one trailing slash (`/start/` means `/start`; `//` and `/start//` are invalid);
- has no empty, `.` or `..` segment;
- contains no `\`, `?`, `#`, and no control, format or white-space character;
- contains no percent-encoded sequence (`%` followed by two hex digits; write the character itself);
- is not at or below a reserved prefix (per segment, ignoring case): `/media`, `/_framework`, `/_content`, `/_blazor`, `/_forgecms` or a prefix from `ForgeCmsOptions.ReservedPrefixes`. With `/api` reserved, `/api` and `/api/x` are invalid and `/apix` is valid.

An invalid permalink, a reserved one included, is ignored with a warning (`InvalidPermalink`, visible in the diagnostics); the page stays at its derived address. The draft check of the admin reports it as an error and blocks saving.

For a page with a valid permalink:

- The permalink serves the page. The form follows the file, not the permalink: a page from `index.md` is served at `<permalink>/`, a single-file page at `<permalink>`.
- The address derived from the file path answers `301` to the permalink, in both forms.
- Page-local files follow the page: `docs/guide/pic.png` with the permalink `/guide` is served at `/guide/pic.png`, and the derived address redirects there. A permalink of `/` places files at `/<file>`.
- A page-local file whose new address would break one of the permalink rules (for example a file name with a space) cannot move. It is then not reachable at all, neither at the new nor at the derived address, and `AssetNotMoved` names it.

### Conflicts

A conflict never crashes the site and never serves a random winner.

- **Duplicate route.** Several files of a `{slug}` collection with the same slug, or two collections that produce the same address: that address answers `404`, no file is served there, one warning (`DuplicateRoute`) names every file. Everything else keeps working. The files stay readable by path (the admin can edit them).
- **Permalink collision.** A permalink that another page also claims, or that equals the address of another page, overview or page-local file: that address answers `404`, no claimant is served there, one warning (`PermalinkCollision`) names every file. The pages whose permalink collided are not moved; they stay at their derived addresses and those do not redirect. Drafts take part in the check, so publishing a draft later cannot silently change another page.

## Aliases

`aliases` in the front matter of a page lists old addresses. A request to an old address answers `301` to the current address of the page, so that links and bookmarks keep working:

```yaml
---
title: About us
aliases:
  - /company
  - /old/about/
---
```

The key is read from the page's own front matter; a value inherited through `cascade` does not count. The target is always the page that declares the alias. An author cannot name a target, so there are no external redirects and no chains: when the page has a `permalink`, the alias goes straight to it. For a page from an `index.md` the target ends with a slash (`/docs/guide/`), as everywhere.

- **Form.** The same rules as for a [permalink](#permalinks), unchanged: exactly one leading `/`, at most 2048 characters, at most one trailing slash, no empty, `.` or `..` segment, none of `\ ? #`, no control, format or white-space character, no percent-encoded sequence, and not at or below a reserved prefix (the fixed ones and `ForgeCmsOptions.ReservedPrefixes`). `/old` and `/old/` are the same alias; the form of the page does not change.
- **Type.** A list of text, or a single text (one alias). Anything else, and every item that is not text, is ignored.
- **Limits.** At most 32 aliases per page and 10,000 in the whole site (pages in the ordinal order of their path); the rest is ignored.
- **Answer.** `301` only, the query string is kept (re-encoded), `Location` never names a host, and the answer is never stored in the page cache. Only `GET` and `HEAD` are redirected, like every other redirect.
- **Order.** Real content (a page, an overview, a page-local file) comes first, then the derived addresses of pages moved by a permalink, then aliases, then paging. An alias that equals any existing address is dropped with a warning (`AliasCollision`, naming file and value); the existing address keeps working. When two pages claim the same alias, that address answers `404` and one warning (`AliasCollision`) names all files.
- **Invalid values.** An invalid alias is ignored with a warning (`InvalidAlias`, naming file and value); the page stays reachable. Aliases beyond a limit are ignored with a warning (`InvalidAlias`).
- **Drafts.** The alias of a draft behaves like the draft: for the public it answers the same `404` as an unknown address and reveals nothing; a request that may see drafts is redirected to the draft. Aliases of drafts take part in collision detection, so that publishing a draft later cannot silently change another page, and they are not exported.

`IContentRouteIndex.GetAliasesAsync` lists the aliases that are served (alias, target, draft flag); the static export uses it, see [Static export](static-export.md). A page that is not served (for example after a duplicate route) has no aliases. The rules live in the route index of the store, not in the request pipeline.

## Broken files

A broken file is skipped with a warning and the rest of the site keeps working.

| Problem | Effect | Code |
| --- | --- | --- |
| Invalid front matter (YAML error, front matter not closed, wrong type of a typed key) | The file is skipped. The warning names file, line and column. | `InvalidFrontMatter` |
| A file cannot be read | The entry of the last scan, if any, is kept. | `Unreadable` |
| A file name that is not a valid content path | The file is skipped. | `InvalidPath` |
| A collection folder does not exist | The collection is empty. | `MissingFolder` |
| A symbolic link | It is ignored. | `SymbolicLink` |

Only an invalid `forgecms.yaml` (and a missing or unreadable content root) stops the start. See [Diagnostics](diagnostics.md) for how the warnings are shown.

## Markdown

Markdown is rendered with [Markdig](https://github.com/xoofx/markdig) and its advanced extensions (tables, footnotes, task lists and others), plus directives, see [Directives](directives.md).

- **Raw HTML is rendered as written.** Unless `ForgeCmsOptions.DisableHtml` is `true`, HTML in a Markdown file is part of the page, including `<script>` elements, event handler attributes and `javascript:` links in raw `<a>` tags. ForgeCMS does not sanitize it. The default Content Security Policy blocks inline scripts, event handler attributes and inline styles in the browser, but the markup is still delivered. Treat every author as someone who can publish markup. See [Security](security.md#raw-html-in-markdown).
- With `DisableHtml = true` raw HTML is shown as text.
- Links and images written in Markdown syntax are checked: a scheme other than `http`, `https` or `mailto` (for example `javascript:`) is replaced by `#`. Relative links stay.
- Rendered fragments are cached per content version; a change to a file invalidates them.

### Links and images between files

A link such as `[guide](/docs/guide/)` or an image such as `![x](diagram.png)` is a normal address. Relative targets are resolved the way a browser does, against the address of the page, which is why page-local files sit at `<page address>/<file>`. The link check reports targets that resolve to nothing (`BrokenInternalLink`, `BrokenAssetReference`), also in raw HTML that is rendered (`<img src>`, `<a href>` and the other elements listed in [Diagnostics](diagnostics.md#raw-html)). External links are only classified and never requested.

## Files that are not Markdown

### Page-local files

A file in the same folder as an `index.md` page, that is not Markdown, is served at `<page address>/<file name>`: `docs/getting-started/diagram.png` is `/docs/getting-started/diagram.png`. Only files directly in that folder count, and only for a page from an `index.md`; a single-file page such as `about.md` has none, and a file in a subfolder is served only when that subfolder has an `index.md` of its own. The files of a draft page are drafts too.

With [languages](#languages), page-local files in a language folder (`de/pages/docs/guide/only-de.png`) are listed by the asset store, readable and raise asset change events like the shared ones; the asset store uses the same scan as the route index. When a file exists both shared and in the language folder, the language folder's file wins for that language without a warning. A folder that looks like a language but is not configured is a normal folder and contributes nothing.

### Global assets: `media/`

Files below `media/` at the top of the content root are served at `/media/...`. They belong to no collection and are never pages.

### Rules for all assets

- The media type comes from the file extension (the allow-list below). Below `media/` a companion file `<name>.<ext>.meta.json` with `{"contentType": "image/png"}` can set the type; the value must be on the allow-list, the file at most 4096 bytes. An invalid companion is ignored and reported (`InvalidCompanion`, `DisallowedMediaType`). There is no content sniffing, and every asset response carries `X-Content-Type-Options: nosniff`.
- Allow-list by extension: `.png .jpg .jpeg .gif .webp .avif .bmp .ico .pdf .txt .csv .json .woff .woff2 .ttf .otf .mp3 .ogg .wav .m4a .mp4 .webm .ogv .zip`. Any other extension, **including `.svg`**, has no allowed type and is delivered as a download (`Content-Disposition: attachment`, `application/octet-stream`) with a warning in the log.
- Never addressable, whatever the folder: names that start with a dot, and files ending in `.md`, `.markdown`, `.yaml`, `.yml` or `.meta.json`. That keeps `forgecms.yaml`, your Markdown sources and the companion files private.
- Writing is possible only below `media/` and only through the asset store (`IAssetStore`, `SaveAsset`); the admin has an assets page for list, upload and replace (no delete yet). A `SaveAsset` is checked by the core before the store (see [Security](security.md#uploads-and-content-files-are-untrusted)): only PNG, JPEG, GIF, WebP, AVIF and PDF are accepted, the extension must match the leading bytes, SVG is always refused, and the size limit is `Uploads.MaxBytes` (default 10 MB). The store has its own limit, `FlatFileOptions.MaxAssetBytes`, and its allow-list.
- Delivery supports `ETag`, conditional requests and single byte ranges. `AssetCacheMaxAge` sets the `max-age` (default 0).
- Uploads and files in the content root are untrusted data. See [Security](security.md).

## Authors

A profile is one file in the folder `authors/`, for example `authors/jane-doe.md`. The file name in address form (see the slug rules above) is the identifier of the author. The body of the file is not used and never published. Only files directly in `authors/` count; `index.md`, `_index.md` and files in sub-folders are ignored with an `InvalidAuthorProfile` warning, and so is a second file with the same identifier (the first one in the ordinal order of the paths wins).

| Key | Rule |
| --- | --- |
| `name` | Required, plain text, at most 100 characters. |
| `bio` | Plain text, at most 1,000 characters. Markdown and HTML are not interpreted; they are shown as written, encoded. |
| `avatar` | A file of the same site, written as a site-relative address (`/assets/jane.png`). A scheme, `//`, a query, a fragment, `.` or `..` segments are rejected. |
| `links` | At most 10 entries, each with `title` (at most 100 characters) and `url` (at most 500 characters). Only `http` and `https` are accepted; `mailto:` and every other scheme is ignored with an `InvalidAuthorLink` warning. Links are rendered with `rel="nofollow noopener noreferrer"`. |

A site has at most 1,000 profiles; the rest is ignored with `AuthorLimitExceeded`. A profile with `draft: true` or a future `publishAt` is not public: it has no page and is indistinguishable from a missing one. The owner of a profile and the path of the file are never published. Control characters are removed from every text.

A post names its authors with `authors: [jane-doe]` (a list of identifiers in exactly the address form, at most 10 per post). An unknown or invalid identifier is ignored with `UnknownAuthor` or `InvalidAuthor`; the post stays visible. The free-text key `author: Jane Doe` is ordinary metadata and is never matched with a profile.

| Address | Shows |
| --- | --- |
| `/authors/` | The overview: every author with the number of posts. Served only when at least one profile exists. |
| `/authors/<id>/` | The published, publicly addressed items that name the author, newest first. Draft and scheduled items are neither listed nor counted. |
| `/authors/<id>/page/2/` | The following pages, `ForgeCmsOptions.TermPageSize` items per page, with the same redirect and `404` rules as term pages. |

The profile files are not served as pages. Real content at an author address wins; the author address is dropped and `AuthorAddressCollision` names it. A language folder holds one profile per language (`de/authors/jane-doe.md`); a language without its own profile of an identifier uses the profile of the default language. In a language other than the default an author page exists only if the author has a published post in that language or a published profile file of its own there; otherwise the address is unknown, and the author overview of the language exists only if at least one author page does. Drafts never make an author page exist. Author pages are part of the sitemap and the [static export](static-export.md); the feeds carry no author names. Editors and administrators edit profiles through the normal content rules; to edit them in the admin, configure a collection with the folder `authors`. A change to any content, and a change to a profile in particular, clears the cached pages. The default theme renders the author box and the author page.

## Reading aids

Five aids help readers move through content. Each is a typed, replaceable [slot](templates.md#reading-aids) with its own model; the core computes the models, a theme draws them. An aid that does not apply (or that failed) is simply missing; a problem in content is a warning (see [Diagnostics](diagnostics.md)), never an error.

| Aid | For | Rule |
| --- | --- | --- |
| Table of contents (`PageToc`) | posts and pages | Only with `showToc: true` (own front matter or `cascade`). Read from the rendered, cached HTML: headings of the levels 2 to 4 that carry an `id` the renderer wrote (or a hand-written raw HTML heading with a safe id: letters, digits, `-`, `_`, `.`, at most 100 characters), in document order, as a flat list; headings inside directives count, empty headings and repeated ids do not. At least 2 entries, otherwise none. At most 100 entries of 200 characters each; beyond that the list is cut and `ReadingAidsLimitExceeded` (`toc`) is reported. The text of an entry is plain text (tags removed, entities decoded); the template encodes it. |
| Reading time (`ReadingTime`) | posts | The words of the rendered text (code counts) divided by 200 words per minute, rounded up, at least 1 minute; none for a text without words. Words are runs of letters and digits between spaces, so for languages written without spaces (Chinese, Japanese) the value is too low. |
| Series (`SeriesNavigation`) | posts | `series: "Name"` (1 to 100 characters) and an optional `seriesOrder: 3`. Members are the publicly listed posts of the same collection and language with the same name, compared without regard to case and after trimming; the name shown is the one written in the current post. Order: `seriesOrder` ascending, then `date` ascending, then path; posts without `seriesOrder` come after those with one. A series with one member shows nothing. |
| Previous/next (`PostNavigation`) | posts | Over the publicly listed posts of the collection in the same language, in the collection's sort field read ascending: *Previous* is the earlier post (older, lower `order`), *Next* the later one, whatever the direction of the collection's overview. The first and the last post have one side only; a collection with one post has none. |
| Related posts (`RelatedPosts`) | posts | Posts of the same collection and language that share tags with the post. Score: number of shared tags; ties newest first, then path; never the post itself; 3 cards. Looked at are the first 10 tags of the post and the 100 newest items of each tag. |

Only publicly listed items are ever linked: a draft, a scheduled post and a post in review appear in no aid (the route index decides). On a multilingual site every aid reads one language only; on a fallback page (the default-language page at a prefixed address) the aids are those of the default language.

**Limits and cost.** The members and neighbours of a collection are computed once per collection and language and kept until the next `ContentChanged` or `SiteConfigurationChanged`. Up to 5,000 posts per collection and language: beyond that a post has no series navigation and no previous/next link, and `ReadingAidsLimitExceeded` (`collection`) is reported; table of contents, reading time and related posts are not affected. Every content page carries the cache tag of its collection, so a change in the collection (also an edit in an unlisted collection) drops all its cached pages. On a change the snapshots are dropped before the page-cache tags, so a page rendered in between is built from fresh snapshots; the one remaining window is a render that started before the snapshots were dropped and ends after the tags were removed, which can cache the old neighbours until the entry expires or the next change. The values (200 words per minute, 3 related posts, the limits) are constants, not options.

**Preview.** The preview of a draft shows the table of contents and the reading time only; series, previous/next and related posts name other items and are left out.

**Invalid values** never fail a page: `showToc` that is not `true` or `false` gives `InvalidShowToc` and no table of contents; `series` that is not a text of 1 to 100 characters or `seriesOrder` that is not an integer gives `InvalidSeries` and the post is in no series.

