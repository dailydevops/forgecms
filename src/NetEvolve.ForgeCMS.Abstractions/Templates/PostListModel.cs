namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Model of <see cref="PostList"/>.</summary>
/// <param name="Title">The list title.</param>
/// <param name="Posts">The posts of the current page.</param>
/// <param name="Page">The current page, starting at 1.</param>
/// <param name="PageCount">The total number of pages.</param>
/// <param name="PreviousPageUrl">The address of the previous page, or <see langword="null"/> when there is none. Routing fills it; it is site-relative or absolute as routing provides it.</param>
/// <param name="NextPageUrl">The address of the next page, or <see langword="null"/> when there is none. Routing fills it; it is site-relative or absolute as routing provides it.</param>
/// <param name="Intro">The rendered body of the section's <c>_index.md</c>, or <see langword="null"/> when there is none; themes show it above the list.</param>
public sealed record PostListModel(
    string Title,
    IReadOnlyList<PostCardModel> Posts,
    int Page,
    int PageCount,
    Uri? PreviousPageUrl = null,
    Uri? NextPageUrl = null,
    RenderFragment? Intro = null
) : ForgeModel;
