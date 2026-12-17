namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="PostCard"/>.</summary>
/// <param name="Url">The post URL.</param>
/// <param name="Title">The post title.</param>
/// <param name="Date">The publication date, or <see langword="null"/> when the post has none; themes omit it.</param>
/// <param name="Summary">The post summary.</param>
public sealed record PostCardModel(Uri Url, string Title, DateTimeOffset? Date, string Summary) : ForgeModel;
