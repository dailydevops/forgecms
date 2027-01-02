namespace NetEvolve.ForgeCMS.Export;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Robots;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Taxonomy;

/// <summary>
/// Enumerates the published routes, renders them through <see cref="IPageRenderer"/> and writes the files; copies the
/// media and the page-local files that the site serves, read only through <see cref="IAssetStore"/>.
/// </summary>
internal sealed partial class StaticExporter(
    IContentStore store,
    IContentRouteIndex index,
    ISiteConfigurationProvider configuration,
    IPageRenderer renderer,
    ReservedPathPolicy reserved,
    DocumentRegistry documents,
    IConfiguration hostConfiguration,
    IHostEnvironment environment,
    IServiceProvider provider,
    IOptions<ForgeCmsOptions> options,
    ILogger<StaticExporter> logger,
    DynamicSlotFiller? dynamicSlots = null,
    DynamicSlotSet? dynamicSet = null,
    IAssetStore? assets = null
)
{
    /// <summary>The largest file that is written.</summary>
    internal const int MaxFileBytes = 16 * 1024 * 1024;

    private const int AssetPageSize = 100;

    private HashSet<string> _written = new(OutputPaths.PathComparer);
    private readonly HashSet<string> _dirs = new(OutputPaths.PathComparer);
    private readonly List<(string Folder, string Address)> _pageFolders = [];

    // The section folders of the published items, per language (the default language, or "" on a single-language site).
    private readonly Dictionary<string, SortedSet<string>> _sectionFolders = new(StringComparer.Ordinal);
    private readonly List<string> _defaultPages = [];
    private readonly List<(string Folder, string Address)> _defaultPageFolders = [];
    private readonly List<string> _exported = [];
    private readonly List<string> _skipped = [];
    private readonly List<string> _failed = [];
    private string _root = string.Empty;

    /// <summary>How written file paths are compared; the same rule as <see cref="OutputPaths"/> applies by default.</summary>
    internal StringComparer FileComparer { get; set; } = OutputPaths.PathComparer;

    internal async Task<ExportResult> ExportAsync(
        string outputDirectory,
        bool overwrite,
        IEnumerable<EndpointDataSource> endpointSources,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        _root = PrepareDirectory(outputDirectory, overwrite);
        _written = new HashSet<string>(FileComparer);
        foreach (var collection in configuration.Current.Collections)
        {
            await ExportItemsAsync(collection, ct).ConfigureAwait(false);
            await ExportOverviewAsync(collection, null, ct).ConfigureAwait(false);
            await ExportSectionOverviewsAsync(collection, null, ct).ConfigureAwait(false);
            foreach (var language in OtherLanguages())
            {
                await ExportOverviewAsync(collection, language, ct).ConfigureAwait(false);
                await ExportSectionOverviewsAsync(collection, language, ct).ConfigureAwait(false);
            }
        }

        await ExportTermsAsync(null, ct).ConfigureAwait(false);
        await ExportAuthorsAsync(null, ct).ConfigureAwait(false);
        foreach (var language in OtherLanguages())
        {
            await ExportTermsAsync(language, ct).ConfigureAwait(false);
            await ExportAuthorsAsync(language, ct).ConfigureAwait(false);
        }

        // After everything a language has of its own: a fallback page never takes the place of real content.
        await ExportFallbackPagesAsync(ct).ConfigureAwait(false);
        await ExportMediaAsync(ct).ConfigureAwait(false);
        await ExportPageFilesAsync(ct).ConfigureAwait(false);
        await ExportFallbackFilesAsync(ct).ConfigureAwait(false);
        await ExportThemeAssetsAsync(endpointSources, ct).ConfigureAwait(false);
        // Last, so that an alias page never takes the place of a file that is already written.
        await ExportAliasesAsync(ct).ConfigureAwait(false);
        // Documents come last of all: they never take the place of content, an alias page or a file.
        await ExportDocumentsAsync(ct).ConfigureAwait(false);
        return new ExportResult([.. _exported], [.. _skipped], [.. _failed]);
    }

    // The languages other than the default one; none on a site with one language.
    private IEnumerable<SiteLanguage> OtherLanguages() =>
        configuration.Current.IsMultilingual
            ? configuration.Current.Languages.Where(l => !LanguageAddresses.IsDefault(configuration.Current, l))
            : [];

    // The same rule as the routing: the configured tag on a site with several languages, otherwise null.
    private string? LanguageOf(string? tag) =>
        configuration.Current is { IsMultilingual: true } site ? LanguageAddresses.TagOf(site, tag) : null;

    private string PrepareDirectory(string outputDirectory, bool overwrite)
    {
        var full = OutputDirectoryGuard.Validate(
            outputDirectory,
            "output directory",
            "The export",
            hostConfiguration,
            environment,
            provider,
            nameof(outputDirectory)
        );
        if (Directory.Exists(full))
        {
            if (!overwrite && Directory.EnumerateFileSystemEntries(full).Any())
            {
                throw new InvalidOperationException(
                    "The output directory is not empty. Pass overwrite to write into it; nothing is deleted."
                );
            }
        }
        else
        {
            _ = Directory.CreateDirectory(full);
        }

        return full;
    }

    private async Task ExportItemsAsync(CollectionDefinition collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var page = 1;
        _sectionFolders.Clear();
        try
        {
            while (true)
            {
                var result = await store
                    .QueryAsync(
                        new ContentQuery(
                            collection.Name,
                            CollectionDefinition.MaxPageSize,
                            false,
                            collection.Sort,
                            page
                        ),
                        ct
                    )
                    .ConfigureAwait(false);
                foreach (var item in result.Items)
                {
                    SectionOverviews.Collect(configuration.Current, collection, item, _sectionFolders);
                    await ExportItemAsync(item, ct).ConfigureAwait(false);
                }

                if ((long)page * CollectionDefinition.MaxPageSize >= result.TotalCount || result.Items.Count == 0)
                {
                    return;
                }

                page++;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(LogText.Clean(collection.Name), ex);
        }
    }

    private async Task ExportItemAsync(ContentItem item, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(item.Path.Value);
        try
        {
            if (
                item.Draft
                || await index.GetAddressAsync(item.Path, ct).ConfigureAwait(false) is not { IsDraft: false } address
                || await index.ResolveAsync(address.Address, ct).ConfigureAwait(false)
                    is not PageRoute { IsDraft: false } route
            )
            {
                // No address, a draft or a voided route: nothing is named that could reveal a permalink.
                Skip(name, "it has no published address");
                return;
            }

            await WriteAsync(
                    address.Address,
                    new ContentTarget(route, address.Address == "/") { Language = LanguageOf(route.Language) },
                    ct
                )
                .ConfigureAwait(false);
            var isDefault = LanguageOf(route.Language) == LanguageOf(null);
            if (isDefault)
            {
                _defaultPages.Add(address.Address);
            }

            if (item.Path.Value.EndsWith("/index.md", StringComparison.Ordinal) || item.Path.Value == "index.md")
            {
                var folder = item.Path.Value[..Math.Max(0, item.Path.Value.Length - "index.md".Length)];
                _pageFolders.Add((folder, address.Address));
                if (isDefault)
                {
                    _defaultPageFolders.Add((folder, address.Address));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    private async Task ExportSectionOverviewsAsync(
        CollectionDefinition collection,
        SiteLanguage? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(collection.Name);
        try
        {
            if (
                await OverviewAddressAsync(collection, language, ct).ConfigureAwait(false) is not { } root
                || !_sectionFolders.TryGetValue(LanguageOf(language?.Tag) ?? string.Empty, out var folders)
            )
            {
                return;
            }

            foreach (var folder in folders)
            {
                ct.ThrowIfCancellationRequested();
                var address = SectionOverviews.AddressOf(root, folder);
                try
                {
                    if (
                        await SectionOverviews
                            .ConfirmAsync(index, collection, folder, address, ct)
                            .ConfigureAwait(false) is
                        { } route
                    )
                    {
                        await ExportOverviewPagesAsync(collection, address, route, LogText.Clean(address), language, ct)
                            .ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    Fail(LogText.Clean(address), ex);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    private ValueTask<string?> OverviewAddressAsync(
        CollectionDefinition collection,
        SiteLanguage? language,
        CancellationToken ct
    ) =>
        language is null
            ? index.GetOverviewAddressAsync(collection.Name, ct)
            : index.GetLocalizedOverviewAddressAsync(collection.Name, language.Tag, ct);

    // The overviews of tags and categories, every term page and its following pages, exactly as the site serves them:
    // an address that real content owns resolves to something else and is not written here. A language other than the
    // default has its own terms under its prefix; it has no fallback.
    private async Task ExportTermsAsync(SiteLanguage? language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pageSize = TermPageSize.Of(options.Value);
        foreach (var kind in new[] { TermKind.Tag, TermKind.Category })
        {
            var word = TermAddresses.Word(kind);
            try
            {
                var overview = Localized(language, TermAddresses.Overview(kind));
                if (await index.ResolveAsync(overview, ct).ConfigureAwait(false) is TermOverviewRoute route)
                {
                    await WriteAsync(
                            overview,
                            new TermOverviewTarget(route) { Language = LanguageOf(route.Language) },
                            ct
                        )
                        .ConfigureAwait(false);
                }

                var terms = language is null
                    ? await index.GetTermsAsync(kind, ct).ConfigureAwait(false)
                    : await index.GetLocalizedTermsAsync(kind, language.Tag, ct).ConfigureAwait(false);
                foreach (var term in terms)
                {
                    await ExportTermAsync(kind, language, term.Slug, pageSize, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Fail(word, ex);
            }
        }
    }

    private static string Localized(SiteLanguage? language, string address) =>
        language is null ? address : LanguageAddresses.Prefixed(language.Tag, address);

    // The overview of the authors, every author page and its following pages, exactly as the site serves them. A
    // language other than the default names the authors the index serves for it (own profile or the default one).
    private async Task ExportAuthorsAsync(SiteLanguage? language, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pageSize = TermPageSize.Of(options.Value);
        try
        {
            var overviewAddress = Localized(language, AuthorAddresses.Overview);
            if (await index.ResolveAsync(overviewAddress, ct).ConfigureAwait(false) is AuthorOverviewRoute overview)
            {
                await WriteAsync(
                        overviewAddress,
                        new AuthorOverviewTarget(overview) { Language = LanguageOf(overview.Language) },
                        ct
                    )
                    .ConfigureAwait(false);
            }

            var authors = language is null
                ? await index.GetAuthorsAsync(ct).ConfigureAwait(false)
                : await index.GetLocalizedAuthorsAsync(language.Tag, ct).ConfigureAwait(false);
            foreach (var author in authors)
            {
                await ExportAuthorAsync(language, author.Id, pageSize, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail("authors", ex);
        }
    }

    private async Task ExportAuthorAsync(SiteLanguage? language, string id, int pageSize, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var address = Localized(language, AuthorAddresses.Author(id));
        try
        {
            if (
                await index.ResolveAsync(address, ct).ConfigureAwait(false) is not AuthorRoute route
                || route.Id != id
                || (
                    language is null
                        ? await index.GetAuthorItemsAsync(id, 1, pageSize, ct).ConfigureAwait(false)
                        : await index
                            .GetLocalizedAuthorItemsAsync(language.Tag, id, 1, pageSize, ct)
                            .ConfigureAwait(false)
                )
                    is not { } first
            )
            {
                return;
            }

            await WriteAsync(address, new AuthorTarget(route, 1) { Language = LanguageOf(route.Language) }, ct)
                .ConfigureAwait(false);
            var pageCount = Math.Max(1, (int)Math.Ceiling(first.Items.TotalCount / (double)pageSize));
            for (var page = 2; page <= pageCount; page++)
            {
                var pageAddress = Localized(language, AuthorAddresses.Page(id, page));
                if (await index.ResolveAsync(pageAddress, ct).ConfigureAwait(false) is not RouteNotFound)
                {
                    Skip(LogText.Clean(pageAddress), "a content item owns this address");
                    continue;
                }

                await WriteAsync(
                        pageAddress,
                        new AuthorTarget(route, page) { Language = LanguageOf(route.Language) },
                        ct
                    )
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(LogText.Clean(address), ex);
        }
    }

    private async Task ExportTermAsync(
        TermKind kind,
        SiteLanguage? language,
        string slug,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var address = Localized(language, TermAddresses.Term(kind, slug));
        try
        {
            if (
                await index.ResolveAsync(address, ct).ConfigureAwait(false) is not TermRoute route
                || route.Kind != kind
                || route.Slug != slug
                || (
                    language is null
                        ? await index.GetTermItemsAsync(kind, slug, 1, pageSize, ct).ConfigureAwait(false)
                        : await index
                            .GetLocalizedTermItemsAsync(kind, language.Tag, slug, 1, pageSize, ct)
                            .ConfigureAwait(false)
                )
                    is not { } first
            )
            {
                return;
            }

            await WriteAsync(address, new TermTarget(route, 1) { Language = LanguageOf(route.Language) }, ct)
                .ConfigureAwait(false);
            var pageCount = Math.Max(1, (int)Math.Ceiling(first.Items.TotalCount / (double)pageSize));
            for (var page = 2; page <= pageCount; page++)
            {
                var pageAddress = Localized(language, TermAddresses.Page(kind, slug, page));
                if (await index.ResolveAsync(pageAddress, ct).ConfigureAwait(false) is not RouteNotFound)
                {
                    Skip(LogText.Clean(pageAddress), "a content item owns this address");
                    continue;
                }

                await WriteAsync(pageAddress, new TermTarget(route, page) { Language = LanguageOf(route.Language) }, ct)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(LogText.Clean(address), ex);
        }
    }

    private async Task ExportOverviewAsync(
        CollectionDefinition collection,
        SiteLanguage? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(collection.Name);
        try
        {
            if (
                await OverviewAddressAsync(collection, language, ct).ConfigureAwait(false) is not { } address
                || await index.ResolveAsync(address, ct).ConfigureAwait(false) is not SectionOverviewRoute route
            )
            {
                return;
            }

            await ExportOverviewPagesAsync(collection, address, route, name, language, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    // One index call for the count of publicly listed items (hidden items count for nothing, as in the routing), then
    // one resolve and one render per page; the same for the root and every section.
    private async Task ExportOverviewPagesAsync(
        CollectionDefinition collection,
        string address,
        SectionOverviewRoute route,
        string name,
        SiteLanguage? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var first = language is null
            ? await index
                .GetListedItemsAsync(collection.Name, route.Folder, collection.Sort, 1, collection.PageSize, ct)
                .ConfigureAwait(false)
            : await index
                .GetLocalizedListedItemsAsync(
                    collection.Name,
                    language.Tag,
                    route.Folder,
                    collection.Sort,
                    1,
                    collection.PageSize,
                    ct
                )
                .ConfigureAwait(false);
        var pageCount = Math.Max(1, (int)Math.Ceiling(first.TotalCount / (double)collection.PageSize));
        await WriteAsync(
                address,
                new OverviewTarget(route, address, 1, address == "/") { Language = LanguageOf(route.Language) },
                ct
            )
            .ConfigureAwait(false);
        if (pageCount > 1 && collection.PagingStyle == PagingStyle.Query)
        {
            WarnQueryPaging(logger, name);
            _skipped.Add(name);
            return;
        }

        for (var page = 2; page <= pageCount; page++)
        {
            var pageAddress = $"{address.TrimEnd('/')}/{collection.PagingSegment}/{page}";
            if (await index.ResolveAsync(pageAddress, ct).ConfigureAwait(false) is not RouteNotFound)
            {
                // A real content item at that address wins; the page of the overview is not reachable.
                Skip(LogText.Clean(pageAddress), "a content item owns this address");
                continue;
            }

            await WriteAsync(
                    pageAddress,
                    new OverviewTarget(route, address, page, address == "/") { Language = LanguageOf(route.Language) },
                    ct
                )
                .ConfigureAwait(false);
        }
    }

    // A form needs a request (antiforgery token, timestamp); no listing in ExportablePaths changes that.
    private static void RejectForm(byte[] bytes)
    {
        if (FormMarker.IsPresent(bytes))
        {
            throw new InvalidOperationException(
                "The page has a form, which needs a request; a page with a form is not exported."
            );
        }
    }

    private async Task WriteAsync(string address, RenderTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(address);
        try
        {
            // A folder address ends with one slash; the file is the same as without it (docs/guide/index.html).
            var folder = address.Length > 1 && address[^1] == '/' ? address[..^1] : address;
            if (reserved.IsReserved(address) || OutputPaths.FilePath(_root, folder) is not { } file)
            {
                Skip(name, "it is not a valid output address");
                return;
            }

            if (!TryClaim(file))
            {
                Skip(name, "another page was already written to the same file");
                return;
            }

            var bytes = await renderer.RenderPlainAsync(target, ct).ConfigureAwait(false);
            RejectForm(bytes);
            if (DynamicSlotFiller.NeedsFill(bytes))
            {
                // A page with a dynamic slot is a static file only when the owner marked it so; then the slot is rendered once, now.
                if (dynamicSet is null || dynamicSlots is null || !dynamicSet.IsExportable(address))
                {
                    throw new InvalidOperationException(
                        "The page has a dynamic slot and is not listed in DynamicSlotOptions.ExportablePaths."
                    );
                }

                bytes = await dynamicSlots.FillAsync(target, bytes, ct, withSearch: false).ConfigureAwait(false);
                // A dynamic content slot brings its form only now.
                RejectForm(bytes);
            }

            if (bytes.Length > MaxFileBytes)
            {
                throw new IOException("The rendered page is larger than the allowed size.");
            }

            using var content = new MemoryStream(bytes, false);
            await WriteFileAsync(file, OutputPaths.Segments(folder)!, content, ct).ConfigureAwait(false);
            _exported.Add(name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    // A static site cannot send a 301: every alias becomes a small page that moves the visitor with a meta refresh. The
    // alias of a draft is not written and not named, so that the export reveals nothing about it.
    private async Task ExportAliasesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            foreach (var alias in await index.GetAliasesAsync(ct).ConfigureAwait(false))
            {
                if (!alias.IsDraft)
                {
                    await ExportAliasAsync(alias, ct).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail("aliases", ex);
        }
    }

    private async Task ExportAliasAsync(AliasRoute alias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(alias.Alias);
        try
        {
            // The site decides: the alias must still resolve to a redirect to the target the index lists.
            if (
                reserved.IsReserved(alias.Alias)
                || reserved.IsReserved(alias.Target)
                || !RequestPaths.IsAcceptable(alias.Target)
                || await index.ResolveAsync(alias.Alias, ct).ConfigureAwait(false)
                    is not RouteRedirect { IsDraft: false } redirect
                || redirect.Target != alias.Target
                || OutputPaths.FilePath(_root, alias.Alias) is not { } file
            )
            {
                Skip(name, "it is not a valid output address or not a redirect of the site");
                return;
            }

            if (!TryClaim(file))
            {
                Skip(name, "another page was already written to the same file");
                return;
            }

            using var content = new MemoryStream(
                AliasPage.Render(alias.Target, AbsoluteUrls.Resolve(configuration.Current, alias.Target)),
                false
            );
            await WriteFileAsync(file, OutputPaths.Segments(alias.Alias)!, content, ct).ConfigureAwait(false);
            _exported.Add(name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    // A document is written under its address as file name (/sitemap.xml becomes sitemap.xml). Its name was checked when it
    // was registered, so the active-extension rule for uploaded files does not apply to it.
    private async Task ExportDocumentsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var document in documents.All.OrderBy(d => d.Address, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var name = LogText.Clean(document.Address);
            try
            {
                if (
                    reserved.IsReserved(document.Address)
                    || OutputPaths.FilePath(_root, document.Address, true) is not { } file
                )
                {
                    Skip(name, "it is not a valid output address");
                    continue;
                }

                // Real content wins here as in the routing; a draft does not count.
                var found = await index.ResolveAsync(document.Address, ct).ConfigureAwait(false);
                if (!DocumentRegistry.IsFree(found))
                {
                    Skip(
                        name,
                        $"published content hides the document ({LogText.Clean(RouteResolver.Describe(found))})"
                    );
                    continue;
                }

                // The web server would deliver the static file first; the exported site has no better reason to carry the document.
                if (document.Address == RobotsModelFactory.Address && RobotsStaticFile.Find(provider) is not null)
                {
                    Skip(name, "a robots.txt file in the web root hides it");
                    continue;
                }

                if (!TryClaim(file))
                {
                    Skip(name, "another exported file already uses this path");
                    continue;
                }

                byte[] bytes;
                try
                {
                    bytes = await renderer.RenderPlainAsync(new DocumentTarget(document), ct).ConfigureAwait(false);
                }
                catch (ContentNotFoundException)
                {
                    Skip(name, "no component is registered for its slot");
                    continue;
                }

                if (bytes.Length > MaxFileBytes)
                {
                    throw new IOException("The rendered document is larger than the allowed size.");
                }

                using var content = new MemoryStream(bytes, false);
                await WriteFileAsync(file, OutputPaths.Segments(document.Address)![..^1], content, ct)
                    .ConfigureAwait(false);
                _exported.Add(name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Fail(name, ex);
            }
        }
    }

    // A file may not take the place of a directory of an exported file, nor lie below an exported file.
    private bool TryClaim(string file)
    {
        if (_written.Contains(file) || _dirs.Contains(file))
        {
            return false;
        }

        for (
            var d = Path.GetDirectoryName(file);
            d is { Length: > 0 } && d.Length > _root.Length;
            d = Path.GetDirectoryName(d)
        )
        {
            if (_written.Contains(d))
            {
                return false;
            }
        }

        _ = _written.Add(file);
        for (
            var d = Path.GetDirectoryName(file);
            d is { Length: > 0 } && d.Length > _root.Length;
            d = Path.GetDirectoryName(d)
        )
        {
            _ = _dirs.Add(d);
        }

        return true;
    }

    private async Task WriteFileAsync(string file, string[] directories, Stream content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = _root;
        foreach (var segment in directories)
        {
            directory = Path.Combine(directory, segment);
            CreateDirectory(directory);
        }

        if (new FileInfo(file).LinkTarget is not null)
        {
            throw new IOException("The target file is a symbolic link.");
        }

        var temp = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await using (target.ConfigureAwait(false))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await content.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaxFileBytes)
                    {
                        throw new IOException("The file is larger than the allowed size.");
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                }
            }

            File.Move(temp, file, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static void CreateDirectory(string directory)
    {
        var info = new DirectoryInfo(directory);
        if (info.LinkTarget is not null)
        {
            throw new IOException("A directory on the output path is a symbolic link.");
        }

        if (!info.Exists)
        {
            info.Create();
        }
    }

    private async Task ExportMediaAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            foreach (var info in await ListAsync("media/", ct).ConfigureAwait(false))
            {
                var address = "/" + info.Path.Value;
                var name = LogText.Clean(address);
                if (!AssetAddresses.TryParse(address, out var parsed) || parsed != info.Path)
                {
                    Skip(name, "it is not an address the site serves");
                    continue;
                }

                await ExportAssetAsync(info.Path, address, name, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail("media", ex);
        }
    }

    private async Task ExportPageFilesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var (folder, pageAddress) in _pageFolders)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var info in await ListAsync(folder, ct).ConfigureAwait(false))
                {
                    var rest = info.Path.Value[folder.Length..];
                    // Only the files beside the page; Markdown is content, not a file.
                    if (
                        rest.Contains('/', StringComparison.Ordinal)
                        || rest.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        continue;
                    }

                    // The address of a page from an index.md ends with a slash, so the file is named relative to it.
                    var address = pageAddress + rest;
                    var name = LogText.Clean(info.Path.Value);
                    if (
                        reserved.IsReserved(address)
                        || await index.ResolveAsync(address, ct).ConfigureAwait(false)
                            is not PageAssetRoute { IsDraft: false } route
                        || route.Path != info.Path
                    )
                    {
                        Skip(name, "the site does not serve it at the address of its page");
                        continue;
                    }

                    await ExportAssetAsync(info.Path, address, name, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Fail(LogText.Clean(folder), ex);
            }
        }
    }

    // Where a language has no published translation of a published default page, the site serves the default page under
    // the prefix (mode fallback); the same service decides here, so a draft translation counts as none and the
    // not-found mode writes nothing. Real content of the language already owns its address.
    private async Task ExportFallbackPagesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var fallback = provider.GetRequiredService<LanguageFallback>();
        foreach (var language in OtherLanguages())
        {
            foreach (var address in _defaultPages)
            {
                ct.ThrowIfCancellationRequested();
                var prefixed = LanguageAddresses.Prefixed(language.Tag, address);
                try
                {
                    if (
                        await FallbackFreeAsync(prefixed, ct).ConfigureAwait(false)
                        && await fallback
                            .ResolveAsync(language, prefixed, QueryCollection.Empty, ct)
                            .ConfigureAwait(false)
                            is Serve { Target: ContentTarget { IsFallback: true } target }
                    )
                    {
                        await WriteAsync(prefixed, target, ct).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    Fail(LogText.Clean(prefixed), ex);
                }
            }
        }
    }

    // The page-local files of a default page under the prefix, while the page is public and the language has no file of
    // its own at that address.
    private async Task ExportFallbackFilesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var fallback = provider.GetRequiredService<LanguageFallback>();
        foreach (var language in OtherLanguages())
        {
            foreach (var (folder, pageAddress) in _defaultPageFolders)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    foreach (var info in await ListAsync(folder, ct).ConfigureAwait(false))
                    {
                        var rest = info.Path.Value[folder.Length..];
                        if (
                            rest.Contains('/', StringComparison.Ordinal)
                            || rest.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            continue;
                        }

                        var address = LanguageAddresses.Prefixed(language.Tag, pageAddress) + rest;
                        if (
                            reserved.IsReserved(address)
                            || await index.ResolveAsync(address, ct).ConfigureAwait(false)
                                is PageAssetRoute { IsDraft: false }
                            || await fallback
                                .ResolveAsync(language, address, QueryCollection.Empty, ct)
                                .ConfigureAwait(false)
                                is not ServeAsset served
                            || served.Path != info.Path
                        )
                        {
                            continue;
                        }

                        await ExportAssetAsync(info.Path, address, LogText.Clean(address), ct).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    Fail(LogText.Clean(folder), ex);
                }
            }
        }
    }

    // The site serves the fallback only where nothing else answers: no content, or a draft (which counts as none).
    private async Task<bool> FallbackFreeAsync(string address, CancellationToken ct) =>
        await index.ResolveAsync(address, ct).ConfigureAwait(false)
            is RouteNotFound
                or PageRoute { IsDraft: true }
                or PageAssetRoute { IsDraft: true };

    private async Task<List<AssetInfo>> ListAsync(string prefix, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var all = new List<AssetInfo>();
        if (assets is null)
        {
            // A host without an asset store serves no files, so there are none to copy.
            return all;
        }

        for (var page = 1; ; page++)
        {
            var result = await assets
                .ListAsync(new AssetQuery(AssetPageSize, prefix, null, page), ct)
                .ConfigureAwait(false);
            all.AddRange(result.Items);
            if ((long)page * AssetPageSize >= result.TotalCount || result.Items.Count == 0)
            {
                return all;
            }
        }
    }

    private async Task ExportAssetAsync(AssetPath path, string address, string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (OutputPaths.FilePath(_root, address, true) is not { } file)
            {
                Skip(name, "it is not a valid output address");
                return;
            }

            if (!OutputPaths.IsPlainDataName(Path.GetFileName(file)))
            {
                Skip(name, "a static host would run it or read it as configuration");
                return;
            }

            if (assets is null || await assets.GetAsync(path, ct).ConfigureAwait(false) is not { } handle)
            {
                Skip(name, "the asset store does not have it");
                return;
            }

            if (!AssetContentTypes.TryGetInline(handle.Info.ContentType, out _))
            {
                Skip(name, "the site does not show its media type inline");
                return;
            }

            if (handle.Info.Length > MaxFileBytes)
            {
                throw new IOException("The asset is larger than the allowed size.");
            }

            if (!TryClaim(file))
            {
                Skip(name, "another exported file already uses this path");
                return;
            }

            var stream = await handle.OpenReadAsync(ct).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                await WriteFileAsync(file, OutputPaths.Segments(address)![..^1], stream, ct).ConfigureAwait(false);
            }

            _exported.Add(LogText.Clean(address));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    private void Skip(string name, string reason)
    {
        _skipped.Add(name);
        WarnSkipped(logger, name, reason);
    }

    private void Fail(string name, Exception exception)
    {
        _failed.Add(name);
        WarnFailed(logger, exception, name);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Export skips '{Name}': {Reason}.")]
    private static partial void WarnSkipped(ILogger logger, string name, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Export of '{Name}' failed; continuing with the next page.")]
    private static partial void WarnFailed(ILogger logger, Exception exception, string name);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Collection '{Name}' pages its overview with a query string; follow-up pages cannot be exported as files and are skipped."
    )]
    private static partial void WarnQueryPaging(ILogger logger, string name);
}
