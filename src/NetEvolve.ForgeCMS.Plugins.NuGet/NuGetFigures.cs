namespace NetEvolve.ForgeCMS.Plugins.NuGet;

/// <summary>The figures of one package.</summary>
/// <param name="TotalDownloads">The total downloads of all versions.</param>
/// <param name="LatestVersion">The latest stable version.</param>
internal sealed record NuGetFigures(long TotalDownloads, string LatestVersion);
