namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The reading aids of a post. A <see langword="null"/> member means the aid does not apply.</summary>
public sealed record ReadingAidsModel
{
    /// <summary>Gets the table of contents.</summary>
    public PageTocModel? Toc { get; init; }

    /// <summary>Gets the reading time.</summary>
    public ReadingTimeModel? ReadingTime { get; init; }

    /// <summary>Gets the related posts.</summary>
    public RelatedPostsModel? RelatedPosts { get; init; }

    /// <summary>Gets the series navigation.</summary>
    public SeriesNavigationModel? Series { get; init; }

    /// <summary>Gets the previous and next post.</summary>
    public PostNavigationModel? Navigation { get; init; }
}
