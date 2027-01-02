namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>A file of a collection: its real path, its language-neutral path and its language.</summary>
internal sealed record ScannedFile(string Real, string Neutral, SiteLanguage? Language, bool InLanguageFolder);
