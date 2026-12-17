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

    /// <summary>
    /// Renders the document without any root component a provider adds for the running site (for example the hot reload
    /// script). Used for output that leaves the process, such as the static export.
    /// </summary>
    /// <param name="target">What to render.</param>
    /// <param name="ct">The cancellation token.</param>
    ValueTask<byte[]> RenderPlainAsync(RenderTarget target, CancellationToken ct) => RenderAsync(target, ct);
}
