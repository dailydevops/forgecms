namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Model of <see cref="PostLayout"/>.</summary>
/// <param name="Title">The post title.</param>
/// <param name="Date">The publication date, or <see langword="null"/> when the post has none; themes omit it.</param>
/// <param name="Content">The rendered post content.</param>
public sealed record PostModel(string Title, DateTimeOffset? Date, RenderFragment Content) : ForgeModel
{
    /// <summary>Gets the reading aids (table of contents, reading time, related posts, series, previous and next post). The default has none.</summary>
    public ReadingAidsModel Aids { get; init; } = new();
}
