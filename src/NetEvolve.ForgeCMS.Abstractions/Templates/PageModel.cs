namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Model of <see cref="PageLayout"/>.</summary>
/// <param name="Title">The page title.</param>
/// <param name="Content">The rendered page content.</param>
public sealed record PageModel(string Title, RenderFragment Content) : ForgeModel
{
    /// <summary>Gets the table of contents, or <see langword="null"/> when the page has none. The default is <see langword="null"/>.</summary>
    public PageTocModel? Toc { get; init; }
}
