namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="RelatedPosts"/>.</summary>
/// <param name="Posts">The related posts.</param>
public sealed record RelatedPostsModel(IReadOnlyList<PostCardModel> Posts) : ForgeModel;
