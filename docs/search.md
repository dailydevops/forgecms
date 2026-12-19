# Full-text search

This page describes the **contract** of the full-text search (`NetEvolve.ForgeCMS.Abstractions.Search`). The default theme already renders the search form and the results page. The core fills and holds the index (section [The index of the core](#the-index-of-the-core)); the search page of the core is delivered separately and follows this contract. The section marked "planned" describes its decided behavior.

## Who decides what is searched

The core fills the index (push). It decides which items are public, extracts the plain text from the Markdown and hands finished `SearchDocument` values to an `ISearchIndex`:

| Member | Meaning |
| --- | --- |
| `UpsertAsync(document)` | Adds a document or replaces the one with the same path completely. |
| `RemoveAsync(path)` | Removes a document; an unknown path is ignored. |
| `ReplaceAllAsync(documents)` | Replaces everything (start) and sets the state to `Ready`. |
| `SearchAsync(query)` | Answers one page of hits and the total count. |

An index **never** receives a draft, front matter, Markdown or HTML, and it never decides visibility. A `SearchDocument` has a `Path` (the identity, compared ordinally and case-sensitively), a `Title`, the plain-text `Body`, `Tags` and an optional `Date`. It has no language member: the first version searches the default language only.

A new index is `Building` until the first `ReplaceAllAsync` has completed; it answers with what it holds in every state. `SearchResult.State` tells the page whether to say "the index is being built".

## Query syntax

Plain words. There are no operators, no phrases and no wildcards: `AND`, `OR`, `-`, `"…"` and `*` are ordinary punctuation. Every word of the query must match (AND), as the **beginning of a word** in the title, the tags or the body (`forg` finds `forge` and `Forgery`, `orge` finds nothing).

`SearchQuery.TryCreate(text, page, pageSize, out query, out error)` is the only way to a query, so every index sees the same bounded input:

1. Null or a text longer than 200 UTF-16 code units is rejected (`Empty`, `TooLong`), before anything else is done with it.
2. The text is converted to Unicode form KC and upper-cased with the invariant culture. A broken surrogate, a control character that is not whitespace (`U+0000`, `U+007F`, …) or an unassigned code point rejects the query (`InvalidCharacters`).
3. Words are runs of letters and digits of any script, together with the combining marks that follow them (`हिन्दी` is one word). Whitespace of every form (space, tab, line breaks, no-break and ideographic spaces) and every other character (punctuation, symbols, emoji, format characters) only separate words.
4. Duplicate terms are dropped, the first stays. More than 8 terms reject the query (`TooManyTerms`), a term longer than 64 characters after normalization too (`TermTooLong`). Nothing left is `Empty`.
5. Page 1 to 100 and page size 1 to 50; anything else is `InvalidPaging` (checked first).

`SearchQuery.Text` is the normalized text (terms joined by one space). It is bounded and the only form in which the query is shown again (encoded by the page). The core logs no query text.

## Ranking

The score of a document is the sum, over all terms, of the weights of the fields in which the term matches: **title 4, tag 2, body 1**. A field counts once per term, however often the term occurs in it. Example for `alpha beta`: both in the title is 8, `alpha` in the title and `beta` in the body 5, both in tags 4.

Ties are ordered by **date** (newest first, compared as instants; documents without a date last), then by **path** (ordinal, case-sensitive). The abstract test suite `SearchIndexContractTests` asserts the order with crafted documents.

## Limits

| Limit | Value | When it is exceeded |
| --- | --- | --- |
| Query text | 200 characters | `TooLong` |
| Terms | 8 distinct | `TooManyTerms` |
| One term | 64 characters | `TermTooLong` |
| Page, page size | 100, 50 | `InvalidPaging` |
| Documents in the index | 50,000 | A document with a further path is not added (the core logs a warning). Replacing an existing path always works. |
| Body of a document | 262,144 characters | The text is cut at the limit, never inside a surrogate pair (the core logs a warning). |
| Title of a document | 512 characters | The text is cut at the limit, never inside a surrogate pair. |
| One tag | 64 characters | The tag is cut at the limit, never inside a surrogate pair; the other tags are not affected. |
| Tags of a document | 50 | Only the first 50 are indexed (each is cut as above). |
| Candidates per query | 10,000 | Only the first 10,000 matching documents in ascending ordinal path order are scored and counted; `TotalCount` is at most 10,000. |
| Snippet | 240 characters | The excerpt is cut at the limit. |

All values are constants in `SearchLimits`.

## Hits and snippets

A `SearchHit` carries the path, the title as indexed, the date and a snippet. The address is not part of it; the core resolves it from the route index when it renders.

A snippet is a list of `SearchSnippetPart` (`Text`, `IsMatch`). The text is **plain text, never markup**: the theme encodes it (Razor does) and may mark the matching parts, for example with `<mark>`. Joined, the parts are one contiguous excerpt of the indexed body in its original spelling, at most 240 characters long, containing the first matching body word; a part with `IsMatch` is a whole body word that starts with a query term (the part of it inside the excerpt when it is cut). The list is empty when only the title or a tag matched.

## Slots (optional)

| Slot | Model | Use |
| --- | --- | --- |
| `SearchForm` | `SearchFormModel(Action, Query, ParameterName = "q")` | A GET form. `SiteLayoutModel.Search` carries the model, `null` when there is no search page. Where a theme places it is the theme's choice. The default theme renders it directly after the header, only when `SiteLayoutModel.Search` is not null. |
| `SearchResults` | `SearchResultsModel` | The search page: heading, state, hits and paging. It renders no form; the one form is the `SearchForm` slot. |

`SearchResultsModel.Query` is the normalized query, `Error` the reason a text was rejected, `State` whether the index is complete. The core builds the paging addresses.

## The index of the core

The core registers its own in-memory inverted index as `ISearchIndex` (a host can register its own `ISearchIndex` before `AddForgeCms`; the core then fills that one). It passes the shared `SearchIndexContractTests`. A background service, `SearchIndexer`, fills it; the host start never waits for it, and until the first build has completed the index is `Building`.

**What is indexed.** The same enumeration as the sitemap: the start page and the items of the configured collections, default language only. An item is indexed only when the route index says it is public: it has an address that is not a draft, the address resolves to a non-draft page of the same file, and the page belongs to the default language. Drafts, items in review, unpublished items, items scheduled for the future, translations and files with a duplicate address are never indexed. Title and tags are cut at `SearchLimits.MaxTitleLength` and `MaxTagLength` (at most `MaxTags` tags, from the `tags` front matter key).

**Plain text.** The text of an item is taken from a bounded walk of the Markdown tree (at most 1,048,576 characters of Markdown are parsed). Prose, fenced and indented code blocks and inline code are indexed as plain text; fence markers, the language tag, link targets and Markdown syntax are not. Raw HTML, directives and custom containers (`:::`) and front matter are not searched; the text between two inline HTML tags is prose and is searched. Hostile content stays plain text: the index never holds markup that is interpreted anywhere.

**Updates.** A `ContentChanged` event (a save, a delete, a publish or unpublish, a scheduled publication, a change found by the file watcher) updates that one item: it is indexed when it is public as above, otherwise removed. A `SiteConfigurationChanged` event cancels a running build and starts a complete rebuild. Events that arrive during a build are queued and applied after it; more than 1,000 queued paths are replaced by one rebuild. The route index is refreshed before `ContentChanged` is published, so the update sees the new state.

**Failures.** A failed build keeps the existing state of the index, is logged as an error, never stops the site and is repeated automatically: the first retry after 30 seconds, every later one after 5 minutes (on the host `TimeProvider`). Stopping the host during a build is not an error. A single item that cannot be read or parsed is skipped with the diagnostic [`SearchIndexingFailed`](diagnostics.md) and never fails a build; an item over a limit (more than 50,000 documents, text, title or tags too long) is reported with [`SearchLimitExceeded`](diagnostics.md). Both name the file, are owned by `core.search`, and disappear when the item is indexed again or removed. No search text is logged or reported.

## The search page (planned)

These rules are decided; the delivery follows in separate changes.

- Public search only; signed-in users never see drafts there. The admin keeps its title filter.
- Default address `/search` (configurable, switchable off), query in `?q=`, rendered in the site layout through the replaceable `SearchResults` slot.
- Result pages are never cached and never written to the file cache (`Cache-Control: no-store`); only the empty form page uses the normal cache. All search pages send `X-Robots-Tag: noindex, nofollow`.
- Real content at the search address wins; the search is off there and the diagnostic `SearchShadowed` names address and file.
- The index is built completely in the background at start, then updated on every content change; at render time the core checks every hit against the route index again and drops what is no longer public.
- Raw HTML and directives are not searched.
- The static export writes no search page and exported pages carry no search form.
- Rate limiting per visitor is the business of the host (the core processes no IP addresses); put a rate limiter in front of the search address.

## Writing an index

Derive a test class from `SearchIndexContractTests` (project `NetEvolve.ForgeCMS.Tests.Contracts`), mark it `[InheritsTests]` and override `Create()`. The reference implementation `InMemorySearchIndex` in the same project is simple and not fast; it only exists to prove that the suite is satisfiable.
