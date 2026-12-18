namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

/// <summary>A request the loopback test server received.</summary>
internal sealed record RecordedRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers);
