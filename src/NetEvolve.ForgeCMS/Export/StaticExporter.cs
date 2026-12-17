namespace NetEvolve.ForgeCMS.Export;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Enumerates the published routes, renders them through <see cref="IPageRenderer"/> and writes the files.</summary>
internal sealed partial class StaticExporter(
    IContentStore store,
    IContentRouteIndex index,
    ISiteConfigurationProvider configuration,
    IPageRenderer renderer,
    ReservedPathPolicy reserved,
    IConfiguration hostConfiguration,
    IHostEnvironment environment,
    IServiceProvider services,
    ILogger<StaticExporter> logger
)
{
    /// <summary>The largest file that is written.</summary>
    internal const int MaxFileBytes = 16 * 1024 * 1024;

    private HashSet<string> _written = [];
    private readonly List<string> _exported = [];
    private readonly List<string> _skipped = [];
    private readonly List<string> _failed = [];
    private string _root = string.Empty;

    /// <summary>How written file paths are compared; the same rule as <see cref="OutputPaths"/> applies by default.</summary>
    internal StringComparer FileComparer { get; set; } = StringComparer.FromComparison(OutputPaths.Comparison);

    internal async Task<ExportResult> ExportAsync(string outputDirectory, bool overwrite, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _root = PrepareDirectory(outputDirectory, overwrite);
        _written = new HashSet<string>(FileComparer);
        foreach (var collection in configuration.Current.Collections)
        {
            await ExportItemsAsync(collection, ct).ConfigureAwait(false);
            await ExportOverviewAsync(collection, ct).ConfigureAwait(false);
        }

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
            providers = [.. services.GetServices<IProtectedDirectoryProvider>()];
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

        foreach (var provider in providers)
        {
            var name = LogText.Clean(provider.GetType().Name);
            IReadOnlyCollection<string>? directories;
            try
            {
                directories = provider.GetProtectedDirectories();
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
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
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

            var first = await store
                .QueryAsync(
                    new ContentQuery(collection.Name, collection.PageSize, false, collection.Sort, 1, route.Folder),
                    ct
                )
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
                var pageAddress = $"{(address == "/" ? string.Empty : address)}/{collection.PagingSegment}/{page}";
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
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    private async Task WriteAsync(string address, RenderTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = LogText.Clean(address);
        try
        {
            if (reserved.IsReserved(address) || OutputPaths.FilePath(_root, address) is not { } file)
            {
                Skip(name, "it is not a valid output address");
                return;
            }

            if (!_written.Add(file))
            {
                Skip(name, "another page was already written to the same file");
                return;
            }

            var bytes = await renderer.RenderPlainAsync(target, ct).ConfigureAwait(false);
            if (bytes.Length > MaxFileBytes)
            {
                throw new IOException("The rendered page is larger than the allowed size.");
            }

            WriteFile(file, OutputPaths.Segments(address)!, bytes);
            _exported.Add(name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Fail(name, ex);
        }
    }

    private void WriteFile(string file, string[] segments, byte[] bytes)
    {
        var directory = _root;
        foreach (var segment in segments)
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
            File.WriteAllBytes(temp, bytes);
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
