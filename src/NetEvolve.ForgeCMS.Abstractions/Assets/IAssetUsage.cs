namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>
/// Answers which content uses an asset. The answer comes from the evaluation of the link check, not from a scan per call:
/// it finds exactly the Markdown links and images that check evaluates (absolute, relative, percent-encoded and page-local
/// references). Raw HTML, front matter and directives are not found. References that differ only in case on a
/// case-insensitive file system are not verified; this is a known limit. The service does no authorization; the caller
/// decides who may ask. Without a registered implementation the usage of an asset is unknown.
/// </summary>
public interface IAssetUsage
{
    /// <summary>The largest allowed <c>limit</c> of <see cref="FindAsync"/>.</summary>
    const int MaxLimit = 100;

    /// <summary>
    /// Finds the content that uses an asset: ordered by path (ordinal, ascending), drafts included, at most
    /// <paramref name="limit"/> entries, each content path once. An unknown asset yields an empty list. Only
    /// <see cref="AssetUsageStatus.Current"/> with an empty list means the asset is unused; every other status means the
    /// caller must treat the usage as unknown.
    /// </summary>
    /// <param name="asset">The asset path, as the asset store knows it (for example <c>media/logo.png</c>).</param>
    /// <param name="limit">The most users to return, from 1 to <see cref="MaxLimit"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The users, whether more exist, and the status.</returns>
    /// <exception cref="ArgumentException"><paramref name="asset"/> is uninitialized (<see langword="default"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is below 1 or above <see cref="MaxLimit"/>.</exception>
    ValueTask<AssetUsageResult> FindAsync(AssetPath asset, int limit, CancellationToken cancellationToken);
}
