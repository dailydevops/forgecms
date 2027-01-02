namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A file of one collection folder, see <see cref="PageLookup"/>.</summary>
internal sealed record PageLookupFile(
    string RelativePath,
    IReadOnlyDictionary<string, object?> FrontMatter,
    string Body = ""
)
{
    public PageLookupFile(string relativePath)
        : this(relativePath, new Dictionary<string, object?>()) { }
}
