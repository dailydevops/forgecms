namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Renders a complete HTML document for a target.</summary>
internal interface IPageRenderer
{
    /// <summary>Renders the document as UTF-8 bytes.</summary>
    /// <param name="target">What to render.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="ContentNotFoundException">The content disappeared or is not published; answer 404.</exception>
    ValueTask<byte[]> RenderAsync(RenderTarget target, CancellationToken ct);
}
