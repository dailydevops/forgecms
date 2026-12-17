namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

/// <summary>A collection (content source) of a route index contract test.</summary>
/// <param name="Name">The collection name.</param>
/// <param name="Folder">The folder relative to the content root.</param>
/// <param name="Pattern">The pattern of the collection URLs, <c>{path}</c> or <c>{slug}</c>.</param>
public sealed record RouteSeedSource(string Name, string Folder, string Pattern);
