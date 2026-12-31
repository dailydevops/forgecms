namespace NetEvolve.ForgeCMS.Plugins.Geo;

/// <summary>One page of <see cref="LlmsSection"/>.</summary>
/// <param name="Title">The title.</param>
/// <param name="Url">The absolute address, built from the configured base address.</param>
public sealed record LlmsLink(string Title, Uri Url);
