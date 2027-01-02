namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>
/// Maps the files of one collection folder to URLs (page lookup, FR-17). Pure function: no file access.
/// Precedence per URL: rank 1 <c>a/b/index.md</c>, rank 2 <c>a/b.md</c>, rank 3 section overview.
/// </summary>
public static class ContentIndexBuilder
{
    /// <summary>Builds the route table of a collection.</summary>
    /// <param name="collection">The collection definition.</param>
    /// <param name="files">The files below the collection folder, with already parsed front matter.</param>
    /// <param name="reserved">The reserved prefixes (fixed and host) a permalink must not lie below; <see langword="null"/> means only the fixed ones.</param>
    /// <param name="at">
    /// The instant <c>publishAt</c> is evaluated against; <see langword="null"/> means "not evaluated yet", and a page
    /// with a valid <c>publishAt</c> is hidden like a draft.
    /// </param>
    /// <returns>
    /// The route table and the warnings for ignored files. A URL that several pages of a <c>{slug}</c> collection
    /// claim is left out of the table and reported as <see cref="LookupWarning.DuplicateRoute"/>.
    /// </returns>
    public static ContentIndexResult Build(
        CollectionDefinition collection,
        IEnumerable<LookupFile> files,
        ReservedPrefixSet? reserved = null,
        DateTimeOffset? at = null
    )
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(files);

        var result = PageLookup.Build(
            collection,
            files.Select(f => new PageLookupFile(f.RelativePath, f.FrontMatter, f.Body)),
            reserved,
            at
        );
        return new(
            [
                .. result.Entries.Select(e => new LookupEntry(
                    e.Route,
                    e.Kind switch
                    {
                        PageLookupKind.Page => LookupEntryKind.Page,
                        PageLookupKind.PageAsset => LookupEntryKind.PageAsset,
                        _ => LookupEntryKind.SectionOverview,
                    },
                    e.Path,
                    e.Title,
                    e.IsDraft,
                    e.Metadata,
                    e.Section is { } s ? new LookupSection(s.Path, s.FrontMatter, s.Body) : null,
                    e.Permalink,
                    e.Aliases,
                    e.PublishAt
                )),
            ],
            [.. result.Warnings.Select(w => new LookupWarning(w.Code, w.Message, w.Path) { Arguments = w.Arguments })]
        );
    }
}
