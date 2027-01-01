namespace NetEvolve.ForgeCMS.Caching;

using System.Collections.Concurrent;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The term counts that content pages show. They cover all collections, so a change anywhere can make a cached page
/// wrong; only a count that differs from a shown one clears those pages.
/// </summary>
internal sealed class ShownTerms
{
    // Every count ever shown, not only the last one: an older cached page may show another number than a newer one.
    private readonly ConcurrentDictionary<(string? Language, TermKind Kind, string Slug, int Count), bool> _shown =
        new();

    internal void Add(string? language, TermKind kind, string slug, int count) =>
        _shown[(language, kind, slug, count)] = true;

    /// <summary>Whether a shown count is out of date; the outdated ones are forgotten.</summary>
    internal async ValueTask<bool> AnyOutdatedAsync(IContentRouteIndex index, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var outdated = false;
        foreach (var shown in _shown.Keys)
        {
            var listing = shown.Language is null
                ? await index.GetTermItemsAsync(shown.Kind, shown.Slug, 1, 1, ct).ConfigureAwait(false)
                : await index
                    .GetLocalizedTermItemsAsync(shown.Kind, shown.Language, shown.Slug, 1, 1, ct)
                    .ConfigureAwait(false);
            if ((listing?.Items.TotalCount ?? 0) != shown.Count)
            {
                outdated = true;
                _ = _shown.TryRemove(shown, out _);
            }
        }

        return outdated;
    }
}
