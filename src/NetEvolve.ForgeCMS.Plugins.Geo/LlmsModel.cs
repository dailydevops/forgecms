namespace NetEvolve.ForgeCMS.Plugins.Geo;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="LlmsTemplate"/>.</summary>
/// <param name="SiteName">The site title.</param>
/// <param name="Description">The description, or <see langword="null"/>.</param>
/// <param name="Sections">The collections with their published pages; collections without pages are left out.</param>
public sealed record LlmsModel(string SiteName, string? Description, IReadOnlyList<LlmsSection> Sections) : ForgeModel;
