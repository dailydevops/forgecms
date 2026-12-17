namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.AspNetCore.Http;

/// <summary>The answer to a raw test request.</summary>
/// <param name="Status">The status code.</param>
/// <param name="Headers">The response headers.</param>
/// <param name="Body">The response body as text.</param>
internal sealed record RoutingResponse(int Status, IHeaderDictionary Headers, string Body)
{
    /// <summary>Gets a header value, or an empty string.</summary>
    internal string Header(string name) => Headers.TryGetValue(name, out var value) ? value.ToString() : string.Empty;
}
