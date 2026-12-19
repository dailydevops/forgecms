namespace NetEvolve.ForgeCMS.Plugins.NuGet;

/// <summary>The outcome of one fetch: the figures, or a fixed failure text (never a part of the foreign answer).</summary>
/// <param name="Figures">The figures, or <see langword="null"/> when the fetch failed.</param>
/// <param name="Failure">The fixed reason when <paramref name="Figures"/> is <see langword="null"/>.</param>
internal sealed record NuGetFetchResult(NuGetFigures? Figures, string Failure = "")
{
    internal static NuGetFetchResult Failed(string reason) => new(null, reason);
}
