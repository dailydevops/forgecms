namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="PageToc"/>.</summary>
/// <param name="Entries">The headings in document order.</param>
public sealed record PageTocModel(IReadOnlyList<TocEntry> Entries) : ForgeModel;
