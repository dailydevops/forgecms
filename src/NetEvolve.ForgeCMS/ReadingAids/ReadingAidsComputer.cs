namespace NetEvolve.ForgeCMS.ReadingAids;

using System.Globalization;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Computes the reading aids of a page. Nothing here throws into the page: a problem in one aid is logged, that aid is
/// missing, and the others stay. Everything linked comes from the route index (publicly listed items only).
/// </summary>
internal sealed partial class ReadingAidsComputer(
    IContentStore store,
    IContentRouteIndex index,
    ReadingAidsCache cache,
    ILogger<ReadingAidsComputer> logger
)
{
    internal async ValueTask<ReadingAidResult> ComputeAsync(ReadingAidRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        var path = request.Item.Path.Value;
        var (toc, time) = Scan(request, path);
        if (!request.IsPost || request.IsPreview)
        {
            return new ReadingAidResult(toc, time, null, null, []);
        }

        var series = ReadingAidFields.Series(request.Item.Metadata);
        Warn(request, series);
        SeriesNavigationModel? seriesModel = null;
        PostNavigationModel? navigation = null;
        try
        {
            var snapshot = await cache
                .GetAsync(store, index, request.Collection, request.CollectionName, request.Language)
                .ConfigureAwait(false);
            if (snapshot.ExceedsLimit)
            {
                request.Warnings?.Add(
                    ContentDiagnosticCodes.ReadingAidsLimitExceeded,
                    $"The collection '{request.CollectionName}' has more than {ReadingAidLimits.MaxPostsPerCollection} posts; there is no series navigation and no previous/next link.",
                    ContentDiagnosticArguments.Of(
                        ("kind", "collection"),
                        ("collection", request.CollectionName),
                        ("limit", Number(ReadingAidLimits.MaxPostsPerCollection))
                    )
                );
            }
            else
            {
                navigation = NavigationOf(snapshot, request.Item.Path);
                seriesModel = SeriesOf(snapshot, request.Item.Path, series.Name);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAidFailed(logger, ex, "series and navigation", LogText.Clean(path));
        }

        return new ReadingAidResult(
            toc,
            time,
            seriesModel,
            navigation,
            await RelatedAsync(request, ct).ConfigureAwait(false)
        );
    }

    private (PageTocModel? Toc, ReadingTimeModel? Time) Scan(ReadingAidRequest request, string path)
    {
        var showToc = ReadingAidFields.ShowToc(request.RouteMetadata);
        if (showToc.Invalid)
        {
            request.Warnings?.Add(
                ContentDiagnosticCodes.InvalidShowToc,
                "'showToc' must be true or false; the page has no table of contents.",
                ContentDiagnosticArguments.Of(("file", path))
            );
        }

        if (!showToc.Show && !request.IsPost)
        {
            return (null, null);
        }

        try
        {
            var scan = RenderedHtml.Scan(request.Html);
            PageTocModel? toc = null;
            if (showToc.Show)
            {
                // A table of contents of one entry is no help.
                toc = scan.Headings.Count >= 2 ? new PageTocModel(scan.Headings) : null;
                if (scan.Cut)
                {
                    request.Warnings?.Add(
                        ContentDiagnosticCodes.ReadingAidsLimitExceeded,
                        $"The table of contents is cut: at most {RenderedHtml.MaxEntries} entries of {RenderedHtml.MaxEntryLength} characters are shown.",
                        ContentDiagnosticArguments.Of(
                            ("kind", "toc"),
                            ("file", path),
                            ("limit", Number(RenderedHtml.MaxEntries))
                        )
                    );
                }
            }

            return (toc, request.IsPost ? RenderedHtml.ReadingTime(scan.WordCount) : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAidFailed(logger, ex, "table of contents and reading time", LogText.Clean(path));
            return (null, null);
        }
    }

    private static void Warn(ReadingAidRequest request, SeriesField series)
    {
        var path = request.Item.Path.Value;
        if (series.NameInvalid)
        {
            request.Warnings?.Add(
                ContentDiagnosticCodes.InvalidSeries,
                $"'series' must be a text of 1 to {ReadingAidFields.MaxSeriesNameLength} characters; the post is in no series.",
                ContentDiagnosticArguments.Of(
                    ("kind", "name"),
                    ("file", path),
                    ("limit", Number(ReadingAidFields.MaxSeriesNameLength))
                )
            );
        }

        if (series.OrderInvalid)
        {
            request.Warnings?.Add(
                ContentDiagnosticCodes.InvalidSeries,
                "'seriesOrder' must be an integer; the post is in no series.",
                ContentDiagnosticArguments.Of(("kind", "order"), ("file", path))
            );
        }
    }

    private static PostNavigationModel? NavigationOf(CollectionSnapshot snapshot, ContentPath path)
    {
        var position = snapshot.PositionOf(path);
        if (position < 0)
        {
            return null;
        }

        var previous = position > 0 ? Link(snapshot.Members[position - 1]) : null;
        var next = position < snapshot.Members.Count - 1 ? Link(snapshot.Members[position + 1]) : null;
        return previous is null && next is null ? null : new PostNavigationModel(previous, next);
    }

    private static NavigationItem Link(CollectionMember member) => new(member.Title, member.Url);

    private static SeriesNavigationModel? SeriesOf(CollectionSnapshot snapshot, ContentPath path, string? name)
    {
        if (name is null || snapshot.PositionOf(path) < 0)
        {
            return null;
        }

        var members = snapshot.SeriesOf(name);
        // The name shown is the one written in the current post.
        return members.Count < 2
            ? null
            : new SeriesNavigationModel(
                name,
                [.. members.Select(m => new SeriesEntry(m.Title, m.Url, m.Path == path))]
            );
    }

    // Shared tags ranked: the most shared tags first, then the newest, then the path. Only posts of the same collection.
    private async ValueTask<IReadOnlyList<ContentPath>> RelatedAsync(ReadingAidRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            if (request.TagSlugs.Count == 0)
            {
                return [];
            }

            var scores = new Dictionary<ContentPath, int>();
            foreach (var slug in request.TagSlugs.Take(ReadingAidLimits.RelatedTags))
            {
                var listing = request.Language is null
                    ? await index
                        .GetTermItemsAsync(TermKind.Tag, slug, 1, ReadingAidLimits.RelatedItemsPerTag, ct)
                        .ConfigureAwait(false)
                    : await index
                        .GetLocalizedTermItemsAsync(
                            TermKind.Tag,
                            request.Language,
                            slug,
                            1,
                            ReadingAidLimits.RelatedItemsPerTag,
                            ct
                        )
                        .ConfigureAwait(false);
                foreach (var path in listing?.Items.Paths ?? [])
                {
                    if (path != request.Item.Path)
                    {
                        scores[path] = scores.GetValueOrDefault(path) + 1;
                    }
                }
            }

            // The date, the draft flag and the collection come from the snapshot; only a path it does not know is read.
            var snapshot = await cache
                .GetAsync(store, index, request.Collection, request.CollectionName, request.Language)
                .ConfigureAwait(false);
            var candidates = new List<(ContentPath Path, int Score, DateTimeOffset? Date)>();
            foreach (var (path, score) in scores)
            {
                if (snapshot.MemberOf(path) is { } member)
                {
                    if (!member.Draft && member.Collection == request.CollectionName)
                    {
                        candidates.Add((path, score, member.Date));
                    }

                    continue;
                }

                var item = await store.GetAsync(path, ct).ConfigureAwait(false);
                if (item is { Draft: false } && item.Collection == request.CollectionName)
                {
                    candidates.Add((path, score, item.Date));
                }
            }

            return
            [
                .. candidates
                    .OrderByDescending(c => c.Score)
                    .ThenBy(c => c.Date is null)
                    .ThenByDescending(c => c.Date)
                    .ThenBy(c => c.Path.Value, StringComparer.Ordinal)
                    .Take(ReadingAidLimits.RelatedCount)
                    .Select(c => c.Path),
            ];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogAidFailed(logger, ex, "related posts", LogText.Clean(request.Item.Path.Value));
            return [];
        }
    }

    /// <summary>
    /// Finds the members for the given paths in the snapshots of <paramref name="collections"/>, the collection named
    /// <paramref name="first"/> (when given) first. A path that is in none of them is not in the result.
    /// </summary>
    internal async ValueTask<Dictionary<ContentPath, CollectionMember>> MembersAsync(
        IReadOnlyList<ContentPath> paths,
        IReadOnlyList<CollectionDefinition> collections,
        string? first,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var found = new Dictionary<ContentPath, CollectionMember>(paths.Count);
        try
        {
            foreach (var collection in collections.OrderBy(c => c.Name != first))
            {
                if (found.Count >= paths.Count)
                {
                    break;
                }

                ct.ThrowIfCancellationRequested();
                var snapshot = await cache
                    .GetAsync(store, index, collection, collection.Name, language)
                    .ConfigureAwait(false);
                foreach (var path in paths)
                {
                    if (!found.ContainsKey(path) && snapshot.MemberOf(path) is { } member)
                    {
                        found[path] = member;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The cards are then read from the store, one by one.
            LogAidFailed(logger, ex, "cards", "collection snapshot");
        }

        return found;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reading aid '{Aid}' of '{Path}' failed and is left out.")]
    private static partial void LogAidFailed(ILogger logger, Exception exception, string aid, string path);
}
