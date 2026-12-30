namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// The state of a content item after one save. The newest revision of an item equals the current item; every save,
/// including the first, creates one. A revision carries no comment.
/// </summary>
public sealed record ContentRevision
{
    /// <summary>Initializes a new instance of the <see cref="ContentRevision"/> class.</summary>
    /// <param name="Id">The opaque revision identifier (a GUID string for the built-in stores); not null, empty or whitespace.</param>
    /// <param name="Path">The path of the item the revision belongs to; equals <c>Item.Path</c>.</param>
    /// <param name="Item">The full item snapshot taken after the save, including its new version.</param>
    /// <param name="CreatedAt">The time of the save, in UTC (offset zero).</param>
    /// <param name="AuthorId">The stable subject identifier of the author (<see cref="ContentItem.LastModifiedById"/> at save time), or <see langword="null"/> when unknown.</param>
    /// <exception cref="ArgumentNullException"><paramref name="Item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="Id"/> is blank, <paramref name="CreatedAt"/> is not UTC, or <paramref name="Path"/> differs from <c>Item.Path</c>.</exception>
    public ContentRevision(string Id, ContentPath Path, ContentItem Item, DateTimeOffset CreatedAt, string? AuthorId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Id);
        ArgumentNullException.ThrowIfNull(Item);
        if (CreatedAt.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("CreatedAt must be UTC.", nameof(CreatedAt));
        }

        if (Path != Item.Path)
        {
            throw new ArgumentException("Path must equal Item.Path.", nameof(Path));
        }

        this.Id = Id;
        this.Path = Path;
        this.Item = Item;
        this.CreatedAt = CreatedAt;
        this.AuthorId = AuthorId;
    }

    /// <summary>Gets the opaque revision identifier.</summary>
    public string Id { get; }

    /// <summary>Gets the path of the item the revision belongs to.</summary>
    public ContentPath Path { get; }

    /// <summary>Gets the full item snapshot taken after the save.</summary>
    public ContentItem Item { get; }

    /// <summary>Gets the time of the save, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets the stable subject identifier of the author, or <see langword="null"/> when unknown.</summary>
    public string? AuthorId { get; }
}
