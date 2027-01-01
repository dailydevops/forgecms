# Site configuration

The site is described by one file, `forgecms.yaml`, at the top level of the content root. The flat-file store reads it when the application starts.

- A missing, unreadable or invalid file stops the start with a `SiteConfigurationException` that names the file, the line and the column.
- While the application runs, the file is watched. A valid change is applied. An invalid change is logged (`Invalid site configuration, keeping the last valid one`) and the last valid configuration stays in use. While the file cannot be read or has a YAML syntax error, plugins and enrichers that read settings sections through `ISiteSettings<T>` get the sections of that configuration; `ISiteSettings.GetAsync<T>` and saving in the admin fail until the file is fixed.
- Only this file can stop the start because of its content. Broken Markdown files never do; see [Content](content.md#broken-files).

The content root itself comes from `ForgeCms:ContentRoot`; see [Host API and options](host-api.md#flatfileoptions). A content root that does not exist or is not readable also stops the start (`OptionsValidationException`).

## Example

```yaml
site:
  title: Example Site
  baseUrl: https://example.com
  language: en-US

collections:
  - name: pages
    folder: pages
    urlPattern: /{path}
    sort: order
    defaultSlot: PageLayout

  - name: posts
    folder: posts
    urlPattern: /blog/{slug}
    sort: date desc
    defaultSlot: PostLayout
    listed: [header, footer]
    pageSize: 10
    paging: path
    pagingSegment: page
```

## Rules for the whole file

- The root must be a mapping with the keys `site` (required), `collections`, `publishing` and `consent` (optional).
- Any other top-level key is kept as an unknown section and exposed through `SiteConfiguration.Sections`. The core and the default theme do not read it.
- Inside `site` and inside a collection, unknown keys are an error (`Unknown key 'x'.`), and so is a repeated key. Keys are case-sensitive.
- Values must be scalars unless a key says otherwise.

## `site`

| Key | Required | Type | Default | Meaning and validation |
| --- | --- | --- | --- | --- |
| `title` | yes | text | none | The site title, shown in the page title and the header. Must not be empty. Errors: `The required key 'title' is missing.`, `'title' must not be empty.` |
| `baseUrl` | yes | URL | none | The base URL of the site. It must be an absolute `http` or `https` URL with a host, without user info, query, fragment or control characters; a path is allowed (`https://example.com/base/`). Use `https://`. A relative value such as `/x` is an error. Errors: `'<value>' is not an absolute URL.` (the text does not parse as an absolute URL at all) and `'<value>' is not valid: The base URL must be an absolute http or https URL with a host, without user info, query or fragment. (Parameter 'baseUrl')` (any other violation). Like every configuration error, it stops the start; on a reload the last valid configuration stays. The Milestone 1 core only stores the value (`SiteConfiguration.BaseUrl`) and does not use it when rendering. |
| `language` | no | text | `en` | The language of the site as a BCP 47 tag of the form `language[-script][-region]` (for example `de` or `en-US`). It becomes the `lang` attribute of the page. Error: `'<value>' is not a valid language tag.` |
| `languages` | no | list | none | The content languages, for a site with several. Each entry is a tag (`de`, `en-US`) or a mapping `{ code, name }` with the visible name (1 to 100 characters, no control character). At most 20 entries; tags are compared ignoring case. The list must contain `language`. A list with one entry, or no list, is a single-language site and changes nothing. Errors: `'languages' must be a list...`, `'languages' must not be an empty list...`, `'languages' has more than 20 entries.`, `'<value>' is not a valid language tag...`, `The language '<tag>' is listed twice...`, `'languages' does not contain the default language '<tag>'...`, `The prefix '/<prefix>' of the language '<tag>' is a reserved path prefix of the host.` See [Content: Languages](content.md#languages). |
| `missingTranslation` | no | text | `fallback` | What a visitor gets at the prefixed address of a page without a translation: `fallback` (the core serves the published default-language page there) or `notFound`. Case-insensitive. Only allowed with a `languages` list of at least two entries. Errors: `'missingTranslation' must be 'fallback' or 'notFound'.`, `'missingTranslation' has no effect without 'languages' with at least two entries.` |

## `publishing`

| Key | Required | Type | Default | Meaning and validation |
| --- | --- | --- | --- | --- |
| `review` | no | `true` or `false` | `false` | Switches the [review step](content.md#review-step) on. Only the plain values `true` and `false` are accepted (not `yes`, `1` or a quoted text). Read as `SiteConfiguration.ReviewRequired`. Errors: `'publishing' must be a mapping.`, `Unknown key 'x'.`, `'publishing.review' must be true or false.` Like every configuration error, they stop the start; on a reload the last valid value stays. |

## `consent`

Switches the consent banner of the default theme on. Without this section there is no banner and the rendered pages are unchanged. The texts are mandatory (there is no default text). Read as `SiteConfiguration.ConsentBanner`.

| Key | Required | Type | Default | Meaning and validation |
| --- | --- | --- | --- | --- |
| `title` | yes | text | none | Heading of the banner, 1 to 100 characters. |
| `text` | yes | text | none | Text of the banner, 1 to 1000 characters; line breaks allowed. |
| `acceptLabel` | yes | text | none | Label of the accept button, 1 to 50 characters. |
| `declineLabel` | yes | text | none | Label of the decline button, 1 to 50 characters. |
| `settingsLabel` | yes | text | none | Label of the footer button that reopens the banner, 1 to 50 characters. |
| `version` | no | text | `1` | Version of the text, 1 to 32 characters. A changed version asks every visitor again. |
| `months` | no | whole number | `6` | How long a stored choice is valid, 1 to 12 months, for acceptance and refusal alike. Only a plain number (not quoted, not `6.5`). |

### Texts per language

A site with several languages shows the banner in the language of each page. Instead of the five texts, `consent` then names **keys**; the operator keeps the texts in one YAML file per language in the content root: `texts/consent.de.yaml`, `texts/consent.en.yaml`, one file for each tag of `site.languages` (a site without a list uses the file of `site.language`). The theme ships no such text: it is the operator's (legal) copy.

```yaml
consent:
  titleKey: title
  textKey: text
  acceptLabelKey: accept
  declineLabelKey: decline
  settingsLabelKey: settings
  version: "1"   # one value for all languages
  months: 6
```

```yaml
# texts/consent.en.yaml
title: Privacy
text: We ask before we load anything from third parties.
accept: Accept all
decline: Decline all
settings: Privacy settings
```

| Key | Required | Meaning |
| --- | --- | --- |
| `titleKey`, `textKey`, `acceptLabelKey`, `declineLabelKey`, `settingsLabelKey` | all five, with the keys | The key of each text in the text files. Use either these five or the five plain texts above, not both. The same limits as for the texts apply. |

- A missing file or key for a language falls back to the default language (`site.language`), key by key. The default language must have the file and every key.
- `version` and `months` stay shared: a changed `version` asks every visitor again, in every language. The plain texts above keep working unchanged.
- The text files are part of the configuration: a change reloads it, and an invalid file keeps the last valid configuration, like `forgecms.yaml`.
- Errors (they name the file and, where there is one, line and column): `'consent' takes either the texts ... or the keys ..., not both.`, `The text file of the default language '<tag>' is missing (required by 'consent').`, `The key '<key>' of 'consent.<field>Key' is missing.` (in the default-language file), `The text '<key>' is not valid: ...` (in the file with the text), `The root must be a mapping of key to text.`, `'<key>' must be a scalar value.`, `Duplicate key '<key>'.`
- The `SiteConfiguration.ConsentBanner` is the banner of the default language; `ConsentBannerConfiguration.For(language)` gives the one of a page language, with the fallback of the page language's primary tag (`en-US` takes `en`) and then the default.

Texts must not contain control characters. Errors (file and position, like every configuration error; they stop the start, on a reload the last valid value stays): `'consent' must be a mapping.`, `Unknown key 'x'.`, `The required key 'x' is missing.`, `'consent.<key>' is not valid: ...`, `'consent.months' must be a whole number from 1 to 12.`

The choice is stored only in the browser (`localStorage`, key `forgecms-consent`, value `{choice, date, version}`); no cookie, nothing is sent to the server, so pages stay identical for everyone and cacheable. Without a stored valid choice, declined applies; without script no banner appears and declined applies. Hosts and plugins read the choice with `ForgeConsent.status()` (`"accepted"` or `"declined"`) or by listening to the `forgecms:consent` event on `document` (`event.detail.status`, fired on load and on every change). The banner itself never loads third-party content.

## `collections`

`collections` is a list of mappings. Names are unique and folders are unique (compared ordinally, case-sensitive). A site without `collections` is valid.

| Key | Required | Type | Default | Meaning and validation |
| --- | --- | --- | --- | --- |
| `name` | yes | text | none | The name of the collection. Must not be empty. Duplicate error: `Duplicate collection name '<name>'.` |
| `folder` | yes | path | none | The folder of the collection, relative to the content root, with `/` as separator. No leading or trailing slash, no empty, `.` or `..` segment, no backslash. Errors: `'<value>' is not a valid content folder.`, `Duplicate collection folder '<folder>'.`, and with several languages a folder whose first segment is a language prefix (ignoring case): a language folder above it would be ambiguous. |
| `urlPattern` | yes | pattern | none | The address pattern. It starts with `/`, has no space, backslash, empty, `.` or `..` segment, and contains exactly one placeholder, either `{path}` or `{slug}`. Error: `'<value>' is not a valid URL pattern.` See [Content](content.md#page-lookup). |
| `defaultSlot` | yes | text | none | The layout slot of the pages of the collection: `PageLayout` or `PostLayout`. The loader accepts any text. Another value is not an error at start: the page is rendered with `PageLayout` and the diagnostics report `UnknownSlot`. |
| `sort` | no | `<field> [direction]` | `order asc` | The order of the overview. Field is `order`, `date` or `title`; direction is `asc` (default) or `desc`; both are case-insensitive. Items without a value for the field come last, then by path. Error: `'sort' must be '<order\|date\|title> [asc\|desc]'.` |
| `listed` | no | text or list | `none` | Where the overview of the collection is linked: `none`, `header`, `footer`, `sidebar`, or a list of the last three. `none` cannot be combined with other values and an empty list is an error. The old values `true` and `false` are rejected. |
| `pageSize` | no | integer | `20` | Items per overview page, from 1 to 100. Error: `'pageSize' must be an integer from 1 to 100.` |
| `paging` | no | `path` or `query` | `path` | The address form of the follow-up pages: `/posts/page/2` (path) or `/posts/?page=2` (query). Error: `'paging' must be 'path' or 'query'.` |
| `pagingSegment` | no | text | `page` | The path segment word of `paging: path`. One segment without white space, control characters or any of `/ \ ? # % < > " ' &`, and not `.` or `..`. Combined with `paging: query` it is an error: `'pagingSegment' has no effect together with 'paging: query'.` |

Further rules that follow from the loader:

- A key that must be a scalar but is a list or mapping gives `'<key>' must be a scalar value.`
- `listed` entries are matched case-insensitively. Error for an unknown place: `'<value>' is not a valid listing place. ...`
- `sort`, `paging` and `listed` are checked at load time; a wrong value stops the start.

## Verification

Every YAML example in these documents was loaded with the real `SiteConfigurationLoader` (the full example above parses and gives the collections `pages` and `posts` with the values shown). The error messages in the tables above were produced by feeding the loader one invalid file per message.
