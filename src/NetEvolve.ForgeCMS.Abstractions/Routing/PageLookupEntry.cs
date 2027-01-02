namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One row of the lookup table.</summary>
internal sealed record PageLookupEntry(
    string Route,
    PageLookupKind Kind,
    ContentPath Path,
    string Title,
    bool IsDraft,
    IReadOnlyDictionary<string, object?> Metadata,
    PageLookupSection? Section,
    string? Permalink = null,
    IReadOnlyList<string>? Aliases = null,
    DateTimeOffset? PublishAt = null
);
