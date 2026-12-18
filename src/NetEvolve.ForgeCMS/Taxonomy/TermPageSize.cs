namespace NetEvolve.ForgeCMS.Taxonomy;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>The page size of the term pages, kept inside what the route index accepts.</summary>
internal static class TermPageSize
{
    internal static int Of(ForgeCmsOptions options) =>
        Math.Clamp(options.TermPageSize, 1, CollectionDefinition.MaxPageSize);
}
