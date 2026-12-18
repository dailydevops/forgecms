namespace NetEvolve.ForgeCMS.Abstractions.Assets;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>The answer of <see cref="IAssetUsage.FindAsync"/>.</summary>
/// <param name="Users">The content that references the asset, ordered by path (ordinal, ascending); drafts are included.</param>
/// <param name="HasMore">
/// <see langword="true"/> when more users exist than <paramref name="Users"/> lists (the requested limit or the bound of
/// the evaluation was reached).
/// </param>
/// <param name="Status">
/// How far the answer can be trusted. Only <see cref="AssetUsageStatus.Current"/> with an empty list means the asset is unused.
/// </param>
public sealed record AssetUsageResult(IReadOnlyList<ContentPath> Users, bool HasMore, AssetUsageStatus Status);
