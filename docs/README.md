# ForgeCMS documentation

Documentation for Milestone 1. The quick start is in the [repository README](../README.md).

| Document | Contents |
| --- | --- |
| [Site configuration](site-configuration.md) | Every key of `forgecms.yaml`: type, default and validation error |
| [Content](content.md) | Page lookup rules, front matter fields, permalinks, overviews and paging, drafts, assets, broken files |
| [Directives](directives.md) | Directive syntax, the `note` directive, your own directive |
| [Templates](templates.md) | Slots, replacing a template, themes, the default theme |
| [Host API and options](host-api.md) | Registration, request pipeline, every option, draft preview, hot reload |
| [Admin](admin.md) | What the admin does, authentication and policy |
| [Audit log](audit.md) | The audit file store: mandatory directory, format, retention, failures, erasing a subject |
| [Page view counters](metrics.md) | What is counted (200 and 304), the file store, retention, damaged files, privacy |
| [Diagnostics](diagnostics.md) | Diagnostic codes, where to read them, the draft check |
| [Search](search.md) | The full-text search: query syntax, ranking, limits, what an index receives, the search page and its rules |
| [Forms](forms.md) | Typed contact forms: registration, the directive, spam protection, the `FormSubmitted` event |
| [Documents](documents.md) | Addresses without layout (sitemap, feeds, `robots.txt`): rules, headers, cache, export |
| [Static export](static-export.md) | Writing the published site as static files |
| [Static on demand](static-on-demand.md) | Storing rendered pages as files, the directory rules, what is never written |
| [Cache invalidation](cache-invalidation.md) | Telling other instances about changes with PostgreSQL `LISTEN`/`NOTIFY`: registration, behavior, ownership |
| [Image variants](image-variants.md) | Derived WebP and AVIF assets per placement: storage scheme, triggers, crop, regeneration |
| [Import](import.md) | The import wizard of the admin, its rules (dry run, no overwrite), writing an importer |
| [Migration](migration.md) | What a migration copies, moving the site configuration and typed settings by hand |
| [Data flow](data-flow.md) | What is stored, what is sent, cookies and browser storage |
| [Security](security.md) | Guidance for operators |
| [Testing](testing.md) | The test categories, the quality runs (accessibility, HTML validation, budgets, Lighthouse) and how to run them locally |
| [Benchmarks and load test](../benchmarks/README.md) | How to run the benchmarks and the k6 scenario, baseline numbers |

## How the examples were checked

- Every C# and Razor example that is not a one-line fragment was compiled against the current projects (`src/`) in a scratch project outside the repository, with warnings treated as errors. The one-line fragments are the `ForgeTemplate` line in [Templates](templates.md) and the `using`/registration lines in the README of the default theme. The custom directive, the replacement template and the export call were also run in a host.
- Every `forgecms.yaml` and front matter example was read by the real `SiteConfigurationLoader` or `FrontMatterReader`. Error messages quoted here were produced by these classes.
- The behavior described for addresses, redirects, drafts, compression and headers was observed on the running sample (Development and without Development) with `curl`.
