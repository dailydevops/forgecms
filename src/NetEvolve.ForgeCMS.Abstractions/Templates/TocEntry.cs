namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One heading of a table of contents.</summary>
public sealed record TocEntry
{
    private readonly int _level;

    /// <summary>Initializes a new instance of the <see cref="TocEntry"/> class.</summary>
    /// <param name="id">The anchor id of the heading.</param>
    /// <param name="text">The heading text.</param>
    /// <param name="level">The heading level, 1 to 6.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside 1 to 6.</exception>
    public TocEntry(string id, string text, int level)
    {
        Id = id;
        Text = text;
        Level = level;
    }

    /// <summary>Gets the anchor id of the heading.</summary>
    public string Id { get; init; }

    /// <summary>Gets the heading text.</summary>
    public string Text { get; init; }

    /// <summary>Gets the heading level, 1 to 6; checked again on <see langword="with"/>.</summary>
    public int Level
    {
        get => _level;
        init =>
            _level = value is >= 1 and <= 6
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value), value, "The level must be 1 to 6.");
    }
}
