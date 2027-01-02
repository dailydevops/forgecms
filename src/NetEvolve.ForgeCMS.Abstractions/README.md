# NetEvolve.ForgeCMS.Abstractions

The contracts and models that every ForgeCMS package shares. Themes, plugins and stores compile against this package only; the core and the other packages reference it, and the host composes them.

ForgeCMS is a file-based, Markdown-first content management system for ASP.NET Core, built from Razor Components (.NET 11).

## What is in it

- **Content and assets**: `IContentStore`, `IAssetStore`, `ContentItem`, `ContentPath`, `AssetPath`, with typed exceptions for conflicts and missing items.
- **Configuration**: `SiteConfiguration`, `CollectionDefinition`, `ISiteConfigurationProvider`.
- **Routing**: `IContentRouteIndex` (including `GetListedItemsAsync`, which an implementation must provide for the publicly listed items of an overview page), the resolutions of an address (page, overview, page-local file, redirect, term page, term overview, not found). The index owns the `permalink` and `aliases` rules; `GetAliasesAsync` lists the served aliases (`AliasRoute`) for the static export (a mandatory member, there is no default implementation). Tags and categories: `GetTermItemsAsync` and `GetTermsAsync` are mandatory members of the index; Languages: `SiteLanguage`, `MissingTranslationMode` and `SiteConfiguration.Languages`; the index has mandatory `GetLocalized...` members (overview address, listed items, terms) and `GetLanguageVersionsAsync`, see [Content: Languages](../../docs/content.md#languages). `TermMap` holds the shared rules (address form, limits, merge of spellings, order) a store can reuse. The routing rules of the flat-file and PostgreSQL stores (page lookup, permalinks, aliases, languages, the route table) live here too, as internal types shared with those two packages. Event order: `RefreshAsync(ct)` is a mandatory member (no default implementation); the save and delete commands call it before they publish `ContentChanged`, so the index reflects the change when the event is delivered. Scheduled publishing: `ReEvaluateAsync(at, ct)` is a mandatory member (returns `ReEvaluation` with `ScheduledChange` items and the next due instant), `PublishAtRules.TryParse` holds the format of `publishAt`, and `IContentDraftCheck.CheckPublishAtAsync` is a mandatory member, see [Content: Scheduled publishing](../../docs/content.md#scheduled-publishing).
- **Templates**: the slots (`SiteLayout`, `PageLayout`, `PostLayout`, `PostList`, `PostCard`, `Navigation`, `Header`, `Sidebar`, `Footer`, `NotFound`, `ThemeToggle`, `NoteDirective`) and the optional slots marked `[OptionalSlot]` (`Head`, `Comments`, `ConsentPlaceholder`, `FeedTemplate`, `SitemapTemplate`, `RobotsTemplate`, `TermOverview`, `AuthorOverview`, `AuthorPage`, `AuthorBox`, `PageToc`, `ReadingTime`, `RelatedPosts`, `SeriesNavigation`, `PostNavigation`, `LanguageSwitcher`, `SearchForm`, `SearchResults`), their models, `ForgeTemplate<TModel>`, `ForgeDirective<TModel>` and `IForgeTheme`.
- **Search**: `ISearchIndex` (query, upsert, remove, replace all), `SearchDocument`, `SearchQuery` (the only way to a validated, normalized query: `TryCreate`), `SearchResult`, `SearchHit`, `SearchSnippetPart`, `SearchIndexState`, `SearchLimits`, and the optional slots `SearchResults` and `SearchForm` (`SiteLayoutModel.Search`). The core fills the index with published text only; see [search.md](../../docs/search.md).
- **Diagnostics**: `IContentDiagnostics`, `IContentDraftCheck`, `IAssetUsage` (which content uses an asset), the fixed diagnostic codes and the bounded named `Arguments` of an entry from which a consumer builds a localized text.
- **Preview**: `IPreviewAuthorizer`, which decides who may see drafts (also per item).
- **Uploads**: `IUploadLimits` (the read-only size limit, registered by the core), `UploadNameNormalizer` (the public helper for stored file names), `IUploadScanner` (an optional virus scanner the host supplies), `UploadScanResult`, and `UploadRejectedException` with a fixed `UploadRejectionReason` for refused uploads; the check itself runs in the core for every `SaveAsset`.
- **Review step**: `SubmitContentForReview`, `WithdrawContentFromReview`, `ApproveContent`, `RejectContent`, `InvalidReviewTransitionException` and `SiteConfiguration.ReviewRequired`, see [Content: Review step](../../docs/content.md#review-step).
- **Authorization**: `CmsRight` (the closed list of permissions), `CmsActor` (the stable subject identifier), `ICurrentActorService`, `ICmsAuthorizer` and `PermissionDeniedException`. The writing commands are refused without them; `ContentItem.OwnerId` stores the owner, `ContentChanged.SubjectId` and `AssetChanged.SubjectId` name the actor.
- **Audit**: `IAuditStore` (append and read one bounded page, newest first), `AuditEntry`, `AuditQuery` and `AuditPage`. An entry holds technical identifiers only; the contract has no way to change or delete an entry.
- **Plugins**: `IForgePlugin`, `IForgePluginBuilder`, `AddForgeCmsPlugin<T>()`, `ConfigureServices` on the builder, `HeadContribution`, `HeadContributions` (the core fills `HeadModel` for every page: `Title`, `SiteName`, `Language`, `Kind` (`HeadPageKind`), `Url`, `Image`, `Modified`, `IsDraft` and the existing members) and `ForgePluginRegistration`, which the core and the admin read. A plugin adds directives, slot components, documents at their own address (`AddDocument`, for example `/llms.txt`), head contributions, `robots.txt` rules (`AddRobotsGroup`, data only; the core checks and merges them), Content Security Policy sources (exact `https` origins only), admin pages and navigation entries; nothing is loaded at run time. `[RequiresAdminRight(CmsRight)]` restricts an admin page to one right, and `AddAdminNavigationItem(title, path, requiredRight, order)` shows an entry only to users who hold it.
- **Metrics**: `IMetricsStore` (add daily deltas, read an inclusive range of UTC days), `MetricsBatch`, `MetricsQuery`, `MetricsDay`, `MetricsReport` and `MetricsLimits`. Counters only: page views per confirmed address, searches and searches without results; no search text, IP address or identifier. See [Host API: Metrics](../../docs/host-api.md#metrics-imetricsstore).
- **Caching**: `ISiteCacheInvalidator.InvalidateAllAsync`, with which a plugin drops all cached rendered pages and the static-on-demand files after its data changed (no event, no audit entry, no search rebuild; calls are merged within 60 seconds), see [Plugins: Dropping cached pages](../../docs/plugins.md#dropping-cached-pages).
- **Messaging, Markdown, storage**: change events and commands, `IMarkdownRenderer`, `IMarkdownPipelineConfigurator`, `IProtectedDirectoryProvider`.

## Minimal usage

Implement a contract, for example the decision who may preview drafts. The core asks it only when a request hits a draft, and treats every failure as "no":

```csharp
public sealed class EditorsMayPreview : IPreviewAuthorizer
{
    public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct) =>
        ValueTask.FromResult(context.User.Identity?.IsAuthenticated == true && context.User.IsInRole("editor"));

    public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
        ValueTask.FromResult(context.User.Identity?.IsAuthenticated == true && context.User.IsInRole("editor"));
}
```

The component that renders a slot inherits the slot class and receives its model:

```razor
@inherits PostCard
<article class="my-card">
    <h2><a href="@Model.Url.OriginalString">@Model.Title</a></h2>
    @if (Model.Date is { } date)
    {
        <time datetime="@date.ToString("yyyy-MM-dd")">@date.ToString("yyyy-MM-dd")</time>
    }
    <p>@Model.Summary</p>
</article>
```

The host registers it with `ReplaceTemplate<PostCard, MyPostCard>()` from the `NetEvolve.ForgeCMS` package.

## Documentation

- [Templates and themes](https://github.com/dailydevops/forgecms/blob/main/docs/templates.md)
- [Plugins](https://github.com/dailydevops/forgecms/blob/main/docs/plugins.md)
- [Directives](https://github.com/dailydevops/forgecms/blob/main/docs/directives.md)
- [Host API and options](https://github.com/dailydevops/forgecms/blob/main/docs/host-api.md)
- [Diagnostics](https://github.com/dailydevops/forgecms/blob/main/docs/diagnostics.md)
- [Repository README](https://github.com/dailydevops/forgecms/blob/main/README.md)

The public API is documented with XML comments.
