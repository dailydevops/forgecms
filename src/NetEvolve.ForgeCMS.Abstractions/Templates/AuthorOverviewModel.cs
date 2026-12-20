namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="AuthorOverview"/>.</summary>
/// <param name="Title">The page title (English, as the core sets it for <see cref="HeadModel.Title"/>).</param>
/// <param name="Authors">The authors.</param>
public sealed record AuthorOverviewModel(string Title, IReadOnlyList<AuthorOverviewItem> Authors) : ForgeModel;
