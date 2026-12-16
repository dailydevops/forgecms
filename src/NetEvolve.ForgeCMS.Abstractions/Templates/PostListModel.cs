namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="PostList"/>.</summary>
/// <param name="Title">The list title.</param>
/// <param name="Posts">The posts of the current page.</param>
/// <param name="Page">The current page, starting at 1.</param>
/// <param name="PageCount">The total number of pages.</param>
public sealed record PostListModel(string Title, IReadOnlyList<PostCardModel> Posts, int Page, int PageCount)
    : ForgeModel;
