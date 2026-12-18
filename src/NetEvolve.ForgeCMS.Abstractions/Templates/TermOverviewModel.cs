namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="TermOverview"/>.</summary>
/// <param name="Title">The page title.</param>
/// <param name="Kind">The kind of the listed terms.</param>
/// <param name="Terms">The terms.</param>
public sealed record TermOverviewModel(string Title, TermKind Kind, IReadOnlyList<TermItem> Terms) : ForgeModel;
