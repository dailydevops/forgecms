namespace NetEvolve.ForgeCMS.Http;

/// <summary>Endpoint metadata that marks the ForgeCMS page endpoint as a response that may be compressed.</summary>
internal sealed class PageEndpointMarker
{
    internal static PageEndpointMarker Instance { get; } = new();

    private PageEndpointMarker() { }
}
