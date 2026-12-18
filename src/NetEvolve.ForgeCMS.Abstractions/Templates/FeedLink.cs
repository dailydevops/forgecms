namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A feed autodiscovery link for the document head.</summary>
/// <param name="Title">The feed title.</param>
/// <param name="Url">The feed address.</param>
/// <param name="Format">The feed format.</param>
public sealed record FeedLink(string Title, Uri Url, FeedFormat Format);
