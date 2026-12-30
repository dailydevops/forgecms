namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One entry of a revision list: a <see cref="ContentRevision"/> without the item snapshot.</summary>
public sealed record ContentRevisionSummary
{
    /// <summary>Initializes a new instance of the <see cref="ContentRevisionSummary"/> class.</summary>
    /// <param name="Id">The opaque revision identifier; not null, empty or whitespace.</param>
    /// <param name="Path">The path of the item the revision belongs to.</param>
    /// <param name="CreatedAt">The time of the save, in UTC (offset zero).</param>
    /// <param name="AuthorId">The stable subject identifier of the author, or <see langword="null"/> when unknown.</param>
    /// <exception cref="ArgumentException"><paramref name="Id"/> is blank, or <paramref name="CreatedAt"/> is not UTC.</exception>
    public ContentRevisionSummary(string Id, ContentPath Path, DateTimeOffset CreatedAt, string? AuthorId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Id);
        if (CreatedAt.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("CreatedAt must be UTC.", nameof(CreatedAt));
        }

        this.Id = Id;
        this.Path = Path;
        this.CreatedAt = CreatedAt;
        this.AuthorId = AuthorId;
    }

    /// <summary>Gets the opaque revision identifier.</summary>
    public string Id { get; }

    /// <summary>Gets the path of the item the revision belongs to.</summary>
    public ContentPath Path { get; }

    /// <summary>Gets the time of the save, in UTC.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>Gets the stable subject identifier of the author, or <see langword="null"/> when unknown.</summary>
    public string? AuthorId { get; }
}
