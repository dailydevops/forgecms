namespace NetEvolve.ForgeCMS.Export;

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
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Taxonomy;

/// <summary>
/// Enumerates the published routes, renders them through <see cref="IPageRenderer"/> and writes the files; copies the
/// media and the page-local files that the site serves, read only through <see cref="IAssetStore"/>.
/// </summary>
internal sealed partial class StaticExporter(
    IContentStore store,
    IContentRouteIndex index,
    IAssetStore assets,
    ISiteConfigurationProvider configuration,
    IPageRenderer renderer,
    ReservedPathPolicy reserved,
    IConfiguration hostConfiguration,
    IHostEnvironment environment,
    IServiceProvider provider,
    IOptions<ForgeCmsOptions> options,
    ILogger<StaticExporter> logger
)
{
    /// <summary>The largest file that is written.</summary>
    internal const int MaxFileBytes = 16 * 1024 * 1024;

    private const int AssetPageSize = 100;

    private HashSet<string> _written = new(OutputPaths.PathComparer);
    private readonly HashSet<string> _dirs = new(OutputPaths.PathComparer);
    private readonly List<(string Folder, string Address)> _pageFolders = [];
    private readonly SortedSet<string> _sectionFolders = new(StringComparer.Ordinal);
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
            await ExportOverviewAsync(collection, ct).ConfigureAwait(false);
            await ExportSectionOverviewsAsync(collection, ct).ConfigureAwait(false);
        }

        await ExportTermsAsync(ct).ConfigureAwait(false);
        await ExportMediaAsync(ct).ConfigureAwait(false);
        await ExportPageFilesAsync(ct).ConfigureAwait(false);
        await ExportThemeAssetsAsync(endpointSources, ct).ConfigureAwait(false);
        // Last, so that an alias page never takes the place of a file that is already written.
        await ExportAliasesAsync(ct).ConfigureAwait(false);
        return new ExportResult([.. _exported], [.. _skipped], [.. _failed]);
    }

    private string PrepareDirectory(string outputDirectory, bool overwrite)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        var real = OutputPaths.RealPath(full);
        var contentRoot = hostConfiguration["ForgeCms:ContentRoot"] is { Length: > 0 } configured
            ? configured
            : "content";
        foreach (
            var guarded in new[]
            {
                AppContext.BaseDirectory,
                environment.ContentRootPath,
                Path.GetFullPath(contentRoot, environment.ContentRootPath),
            }.Concat(AnnouncedDirectories())
        )
        {
            var other = OutputPaths.RealPath(guarded);
            if (OutputPaths.IsSameOrBelow(real, other) || OutputPaths.IsSameOrBelow(other, real))
            {
                throw new ArgumentException(
                    "The output directory must not be, contain or lie inside the content root or the application directory.",
                    nameof(outputDirectory)
                );
            }
        }

        if (new DirectoryInfo(full).LinkTarget is not null)
        {
            throw new ArgumentException("The output directory must not be a symbolic link.", nameof(outputDirectory));
        }

        // Top level only (cheap): a directory that directly holds a site configuration is a content root.
        if (File.Exists(Path.Combine(real, "forgecms.yaml")))
        {
            throw new ArgumentException(
                "The output directory must not contain a forgecms.yaml; it looks like a content root.",
                nameof(outputDirectory)
            );
        }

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

    /// <summary>
    /// The union of the directories the stores announce. Fails closed: no provider, a provider that throws, or an
    /// entry that is null, empty or not absolute refuses the export. Messages never contain a path.
    /// </summary>
    private List<string> AnnouncedDirectories()
    {
        var result = new List<string>();
        IProtectedDirectoryProvider[] providers;
        try
        {
            providers = [.. provider.GetServices<IProtectedDirectoryProvider>()];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"The export is refused: a protected directory provider could not be created ({LogText.Clean(ex.GetType().Name)}).",
                ex
            );
        }

        if (providers.Length == 0)
        {
            throw new InvalidOperationException(
                $"The export is refused: no protected directory provider is registered. Register an IProtectedDirectoryProvider (a store registers one; a store without protected directories returns none)."
            );
        }

        foreach (var announcer in providers)
        {
            var name = LogText.Clean(announcer.GetType().Name);
            IReadOnlyCollection<string>? directories;
            try
            {
                directories = announcer.GetProtectedDirectories();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"The export is refused: protected directory provider '{name}' failed ({LogText.Clean(ex.GetType().Name)}).",
                    ex
                );
            }

            if (directories is null)
            {
                throw new InvalidOperationException(
                    $"The export is refused: protected directory provider '{name}' returned no collection."
                );
            }

            foreach (var directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory))
                {
                    throw new InvalidOperationException(
                        $"The export is refused: protected directory provider '{name}' returned an empty or relative directory."
                    );
                }

                result.Add(directory);
            }
        }

        return result;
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
                    CollectSectionFolders(collection, item);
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

            await WriteAsync(address.Address, new ContentTarget(route, address.Address == "/"), ct)
                .ConfigureAwait(false);
            if (item.Path.Value.EndsWith("/index.md", StringComparison.Ordinal) || item.Path.Value == "index.md")
            {
                _pageFolders.Add(
                    (item.Path.Value[..Math.Max(0, item.Path.Value.Length - "index.md".Length)], address.Address)
                );
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    // Candidate section folders: every folder between the collection folder and a published item. The route index
    // confirms each candidate; a folder it does not serve as an overview of this collection is never exported.
    private void CollectSectionFolders(CollectionDefinition collection, ContentItem item)
    {
        var value = item.Path.Value;
        var prefix = collection.Folder + "/";
        if (item.Draft || !value.StartsWith(prefix, StringComparison.Ordinal))
        {
            return;
        }

        var at = value.IndexOf('/', prefix.Length, StringComparison.Ordinal);
        while (at > 0)
        {
            _ = _sectionFolders.Add(value[prefix.Length..at]);
            at = value.IndexOf('/', at + 1, StringComparison.Ordinal);
        }
    }

    private async Task ExportSectionOverviewsAsync(CollectionDefinition collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(collection.Name);
        try
        {
            if (await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false) is not { } root)
            {
                return;
            }

            foreach (var folder in _sectionFolders)
            {
                ct.ThrowIfCancellationRequested();
                var address = root.TrimEnd('/') + "/" + folder + "/";
                try
                {
                    if (
                        await index.ResolveAsync(address, ct).ConfigureAwait(false) is SectionOverviewRoute route
                        && route.Collection == collection.Name
                        && route.Folder.Value == collection.Folder + "/" + folder
                    )
                    {
                        await ExportOverviewPagesAsync(collection, address, route, LogText.Clean(address), ct)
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

    // The overviews of tags and categories, every term page and its following pages, exactly as the site serves them:
    // an address that real content owns resolves to something else and is not written here.
    private async Task ExportTermsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pageSize = TermPageSize.Of(options.Value);
        foreach (var kind in new[] { TermKind.Tag, TermKind.Category })
        {
            var word = TermAddresses.Word(kind);
            try
            {
                var overview = TermAddresses.Overview(kind);
                if (await index.ResolveAsync(overview, ct).ConfigureAwait(false) is TermOverviewRoute route)
                {
                    await WriteAsync(overview, new TermOverviewTarget(route), ct).ConfigureAwait(false);
                }

                foreach (var term in await index.GetTermsAsync(kind, ct).ConfigureAwait(false))
                {
                    await ExportTermAsync(kind, term.Slug, pageSize, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Fail(word, ex);
            }
        }
    }

    private async Task ExportTermAsync(TermKind kind, string slug, int pageSize, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var address = TermAddresses.Term(kind, slug);
        try
        {
            if (
                await index.ResolveAsync(address, ct).ConfigureAwait(false) is not TermRoute route
                || route.Kind != kind
                || route.Slug != slug
                || await index.GetTermItemsAsync(kind, slug, 1, pageSize, ct).ConfigureAwait(false) is not { } first
            )
            {
                return;
            }

            await WriteAsync(address, new TermTarget(route, 1), ct).ConfigureAwait(false);
            var pageCount = Math.Max(1, (int)Math.Ceiling(first.Items.TotalCount / (double)pageSize));
            for (var page = 2; page <= pageCount; page++)
            {
                var pageAddress = TermAddresses.Page(kind, slug, page);
                if (await index.ResolveAsync(pageAddress, ct).ConfigureAwait(false) is not RouteNotFound)
                {
                    Skip(LogText.Clean(pageAddress), "a content item owns this address");
                    continue;
                }

                await WriteAsync(pageAddress, new TermTarget(route, page), ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(LogText.Clean(address), ex);
        }
    }

    private async Task ExportOverviewAsync(CollectionDefinition collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(collection.Name);
        try
        {
            if (
                await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false) is not { } address
                || await index.ResolveAsync(address, ct).ConfigureAwait(false) is not SectionOverviewRoute route
            )
            {
                return;
            }

            await ExportOverviewPagesAsync(collection, address, route, name, ct).ConfigureAwait(false);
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
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var first = await index
            .GetListedItemsAsync(collection.Name, route.Folder, collection.Sort, 1, collection.PageSize, ct)
            .ConfigureAwait(false);
        var pageCount = Math.Max(1, (int)Math.Ceiling(first.TotalCount / (double)collection.PageSize));
        await WriteAsync(address, new OverviewTarget(route, address, 1, address == "/"), ct).ConfigureAwait(false);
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

            await WriteAsync(pageAddress, new OverviewTarget(route, address, page, address == "/"), ct)
                .ConfigureAwait(false);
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

    private async Task<List<AssetInfo>> ListAsync(string prefix, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var all = new List<AssetInfo>();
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

            if (await assets.GetAsync(path, ct).ConfigureAwait(false) is not { } handle)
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
