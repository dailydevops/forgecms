namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="AuthorPage"/>.</summary>
/// <param name="Author">The author.</param>
/// <param name="Posts">The posts of the author, rendered like any post list.</param>
public sealed record AuthorPageModel(AuthorProfile Author, PostListModel Posts) : ForgeModel;
