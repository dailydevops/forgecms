namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="AuthorBox"/>.</summary>
/// <param name="Authors">The authors of the post.</param>
public sealed record AuthorBoxModel(IReadOnlyList<AuthorProfile> Authors) : ForgeModel;
