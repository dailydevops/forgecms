namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>The kind of a route table entry.</summary>
public enum LookupEntryKind
{
    /// <summary>A page whose content is shown directly.</summary>
    Page,

    /// <summary>A section overview (list slot of the collection).</summary>
    SectionOverview,

    /// <summary>A non-Markdown file beside an <c>index.md</c>, served under the page URL.</summary>
    PageAsset,
}
