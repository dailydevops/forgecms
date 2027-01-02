namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>The files of one collection; every language shares them. The documents are keyed by real path.</summary>
internal sealed record CollectionContent(
    CollectionDefinition Collection,
    List<ScannedFile> Pages,
    List<ScannedFile> Assets,
    IReadOnlyDictionary<string, RouteDocument> Documents
);
