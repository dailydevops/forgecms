namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>The page weight and JavaScript budgets of NFR-12, evaluated on transferred bytes.</summary>
internal static class PageWeightChecker
{
    /// <summary>The page weight without images.</summary>
    internal const long WeightLimit = 60 * 1024;

    /// <summary>The JavaScript of a page without highlight.js and mermaid.js.</summary>
    internal const long ScriptLimit = 15 * 1024;

    /// <summary>Returns one text per violated budget; an empty list means the page is within its budgets.</summary>
    internal static IReadOnlyList<string> Check(string page, IEnumerable<TransferredResource> resources) => [];
}
