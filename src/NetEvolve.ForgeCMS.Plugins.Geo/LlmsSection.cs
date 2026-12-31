namespace NetEvolve.ForgeCMS.Plugins.Geo;

/// <summary>One collection of <see cref="LlmsModel"/>.</summary>
/// <param name="Name">The collection name.</param>
/// <param name="Links">The pages, in the order of the route index.</param>
public sealed record LlmsSection(string Name, IReadOnlyList<LlmsLink> Links);
