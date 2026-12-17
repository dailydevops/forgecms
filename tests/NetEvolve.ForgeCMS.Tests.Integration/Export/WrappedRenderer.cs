namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Rendering;

/// <summary>Wraps the renderer; <see cref="Override"/> may return replacement bytes or throw.</summary>
internal sealed class WrappedRenderer(IPageRenderer inner) : IPageRenderer
{
    internal Func<RenderTarget, byte[]?>? Override { get; set; }

    public async ValueTask<byte[]> RenderAsync(RenderTarget target, CancellationToken ct) =>
        Override?.Invoke(target) ?? await inner.RenderAsync(target, ct);
}
