namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="Comments"/>.</summary>
/// <param name="PageUrl">The address of the post the comments belong to.</param>
/// <param name="Title">The post title.</param>
/// <param name="Language">The language of the post as a BCP 47 tag.</param>
public sealed record CommentsModel(Uri PageUrl, string Title, string Language) : ForgeModel;
