namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Model of <see cref="PostLayout"/>.</summary>
/// <param name="Title">The post title.</param>
/// <param name="Date">The publication date, or <see langword="null"/> when the post has none; themes omit it.</param>
/// <param name="Content">The rendered post content.</param>
public sealed record PostModel(string Title, DateTimeOffset? Date, RenderFragment Content) : ForgeModel
{
    /// <summary>Gets the site-relative address of the post, or <see langword="null"/> when it is unknown. The default is <see langword="null"/>.</summary>
    public Uri? Url { get; init; }

    /// <summary>Gets the tags of the post. The default is empty.</summary>
    public IReadOnlyList<TermItem> Tags { get; init; } = [];

    /// <summary>Gets the categories of the post. The default is empty.</summary>
    public IReadOnlyList<TermItem> Categories { get; init; } = [];

    /// <summary>Gets the authors of the post; a theme renders them with <c>new AuthorBoxModel(Model.Authors)</c>. The default is empty.</summary>
    public IReadOnlyList<AuthorProfile> Authors { get; init; } = [];

    /// <summary>Gets the comments model, or <see langword="null"/> when comments are off for the post. The default is <see langword="null"/>.</summary>
    public CommentsModel? Comments { get; init; }

    /// <summary>Gets the reading aids (table of contents, reading time, related posts, series, previous and next post). The default has none.</summary>
    public ReadingAidsModel Aids { get; init; } = new();
}
