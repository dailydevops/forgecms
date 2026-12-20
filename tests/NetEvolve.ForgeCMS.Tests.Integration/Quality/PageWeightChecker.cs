namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>The page weight and JavaScript budgets of NFR-12, evaluated on transferred bytes.</summary>
internal static class PageWeightChecker
{
    /// <summary>The page weight without images, highlight.js and mermaid.js.</summary>
    internal const long WeightLimit = 60 * 1024;

    /// <summary>The JavaScript of a page without highlight.js and mermaid.js.</summary>
    internal const long ScriptLimit = 15 * 1024;

    /// <summary>Returns one text per violated budget; an empty list means the page is within its budgets.</summary>
    internal static IReadOnlyList<string> Check(string page, IEnumerable<TransferredResource> resources)
    {
        var all = resources.ToList();
        var counted = all.Where(static r => !IsExcludedLibrary(r.Url)).ToList();
        var weight = counted.Where(static r => !IsImage(r)).Sum(static r => r.Bytes);
        var script = counted.Where(IsScript).Sum(static r => r.Bytes);
        var violations = new List<string>();
        if (weight > WeightLimit)
        {
            violations.Add($"{page}: page weight without images is {weight} bytes, the budget is {WeightLimit}.");
        }

        if (script > ScriptLimit)
        {
            violations.Add($"{page}: JavaScript is {script} bytes, the budget is {ScriptLimit}.");
        }

        return violations;
    }

    private static bool IsImage(TransferredResource resource) =>
        resource.ResourceType.Equals("image", StringComparison.OrdinalIgnoreCase);

    private static bool IsScript(TransferredResource resource) =>
        resource.ResourceType.Equals("script", StringComparison.OrdinalIgnoreCase);

    // highlight.js and mermaid.js leave both budgets, the JavaScript budget and the page weight (owner decision).
    private static bool IsExcludedLibrary(string url)
    {
        var path = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
        var name = Path.GetFileName(path);
        return path.Contains("/lib/highlightjs/", StringComparison.OrdinalIgnoreCase)
            || (
                name.StartsWith("mermaid", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
            );
    }
}
