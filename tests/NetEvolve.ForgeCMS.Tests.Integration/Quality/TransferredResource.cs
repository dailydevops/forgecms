namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>One response of a page load: its address, the Playwright resource type and the bytes that crossed the wire (headers and body).</summary>
internal sealed record TransferredResource(string Url, string ResourceType, long Bytes);
