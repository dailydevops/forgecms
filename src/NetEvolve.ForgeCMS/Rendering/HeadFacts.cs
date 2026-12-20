namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// What a target tells the head model before it is cleaned and completed: the strings are still raw (front matter text).
/// <see cref="Trail"/> is the breadcrumb trail after the home entry, or <see langword="null"/> for a page without one.
/// </summary>
internal sealed record HeadFacts(HeadPageKind Kind)
{
    internal Uri? Url { get; init; }

    /// <summary>Gets the kind of terms of a term page or term overview, or <see langword="null"/>.</summary>
    internal TermKind? Term { get; init; }

    internal IReadOnlyList<NavigationItem>? Trail { get; init; }

    internal object? Description { get; init; }

    internal object? Summary { get; init; }

    internal object? Image { get; init; }

    internal DateTimeOffset? Published { get; init; }

    internal DateTimeOffset? Modified { get; init; }

    internal IReadOnlyList<string> Authors { get; init; } = [];

    internal bool IsDraft { get; init; }

    /// <summary>Gets what the index says about the address of a content page, for the canonical address and the alternates.</summary>
    internal ContentAddress? Own { get; init; }
}
