namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

/// <summary>A response read from a raw socket: status code, header block and body text.</summary>
internal sealed record RawResponse(int Status, string Headers, string Body)
{
    internal bool HasHeader(string name) =>
        Headers.Split("\r\n").Any(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase));
}
