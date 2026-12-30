namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>A content item, typically a Markdown file with front matter.</summary>
public sealed record ContentItem
{
    /// <summary>Gets the identifier.</summary>
    public required ContentId Id { get; init; }

    /// <summary>Gets the name of the collection the item belongs to.</summary>
    public required string Collection { get; init; }

    /// <summary>Gets the path of the item.</summary>
    public required ContentPath Path { get; init; }

    /// <summary>Gets the title.</summary>
    public required string Title { get; init; }

    /// <summary>Gets the publication date, if any.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Gets a value indicating whether the item is a draft.</summary>
    public bool Draft { get; init; }

    /// <summary>Gets the manual sort order, if any.</summary>
    public int? Order { get; init; }

    /// <summary>
    /// Gets the stable subject identifier of the owner (front matter key <c>owner</c>), or <see langword="null"/> when
    /// the item has no owner. The server sets it from the authenticated actor; a stored value is never changed by an
    /// update. It is not part of <see cref="Metadata"/>. Reader-facing author data (<c>authors</c>) is ordinary metadata.
    /// </summary>
    public string? OwnerId { get; init; }

    /// <summary>
    /// Gets the stable subject identifier of the actor who last modified the item, or <see langword="null"/> when
    /// unknown. The save handler sets it; a store that keeps revisions copies it into the revision
    /// (<see cref="ContentRevision.AuthorId"/>). A store need not persist it with the item: the FlatFile store does not
    /// write it and reads it back as <see langword="null"/>.
    /// </summary>
    public string? LastModifiedById { get; init; }

    /// <summary>Gets the remaining front matter entries.</summary>
    public IReadOnlyDictionary<string, object?> Metadata { get; init; } = new Dictionary<string, object?>();

    /// <summary>Gets the Markdown body.</summary>
    public string Body { get; init; } = string.Empty;

    /// <summary>
    /// Gets the tag of the language of the item (<see cref="Configuration.SiteLanguage.Tag"/>), or <see langword="null"/>
    /// when the site has no language list. The store derives it from the path (file suffix or language folder, see
    /// <see cref="IContentStore"/>); a value set by a caller is ignored on save.
    /// </summary>
    public string? Language { get; init; }

    /// <summary>Gets the version, or <see langword="null"/> when the item is not saved yet.</summary>
    public ContentVersion? Version { get; init; }
}
