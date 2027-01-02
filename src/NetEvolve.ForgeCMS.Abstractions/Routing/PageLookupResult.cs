namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The lookup table of a collection and the warnings.</summary>
internal sealed record PageLookupResult(
    IReadOnlyList<PageLookupEntry> Entries,
    IReadOnlyList<PageLookupWarning> Warnings
);
