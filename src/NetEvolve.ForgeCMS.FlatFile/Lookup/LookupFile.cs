namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>A file of one collection folder, prepared by the caller.</summary>
/// <param name="RelativePath">Forward-slash path relative to the collection folder.</param>
/// <param name="FrontMatter">The already parsed front matter; empty for non-Markdown files.</param>
/// <param name="Body">The Markdown body; empty for non-Markdown files.</param>
public sealed record LookupFile(string RelativePath, IReadOnlyDictionary<string, object?> FrontMatter, string Body = "")
{
    /// <summary>Initializes a file without front matter and body, for example a page-local asset.</summary>
    /// <param name="relativePath">Forward-slash path relative to the collection folder.</param>
    public LookupFile(string relativePath)
        : this(relativePath, new Dictionary<string, object?>()) { }
}
