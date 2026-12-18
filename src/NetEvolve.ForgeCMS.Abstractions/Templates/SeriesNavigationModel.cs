namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="SeriesNavigation"/>.</summary>
/// <param name="Name">The series name.</param>
/// <param name="Entries">The posts of the series in order.</param>
public sealed record SeriesNavigationModel(string Name, IReadOnlyList<SeriesEntry> Entries) : ForgeModel;
