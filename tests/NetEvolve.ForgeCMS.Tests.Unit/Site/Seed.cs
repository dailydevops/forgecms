namespace NetEvolve.ForgeCMS.Tests.Unit.Site;

/// <summary>A synthetic content file.</summary>
internal sealed record Seed(
    string Path,
    string Title,
    string Body = "",
    Dictionary<string, object?>? Meta = null,
    DateTimeOffset? Date = null
);
