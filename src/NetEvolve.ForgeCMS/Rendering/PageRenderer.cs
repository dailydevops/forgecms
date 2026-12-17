namespace NetEvolve.ForgeCMS.Rendering;

using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Runs <see cref="HtmlRenderer"/> on the root slot <see cref="SiteLayout"/>.</summary>
internal sealed class PageRenderer(PageModelBuilder builder, IServiceProvider services, ILoggerFactory loggers)
    : IPageRenderer
{
    public ValueTask<byte[]> RenderAsync(RenderTarget target, CancellationToken ct) => RenderAsync(target, true, ct);

    public ValueTask<byte[]> RenderPlainAsync(RenderTarget target, CancellationToken ct) =>
        RenderAsync(target, false, ct);

    private async ValueTask<byte[]> RenderAsync(RenderTarget target, bool withProvider, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var model = await builder.BuildAsync(target, ct).ConfigureAwait(false);
        var parameters = ParameterView.FromDictionary(
            new Dictionary<string, object?>
            {
                [nameof(ForgeTemplate.Slot)] = typeof(SiteLayout),
                [nameof(ForgeTemplate.Model)] = model,
            }
        );

        var root = (withProvider ? services.GetService<IRootComponentProvider>()?.Root : null) ?? typeof(ForgeTemplate);
        var renderer = new HtmlRenderer(services, loggers);
        await using (renderer.ConfigureAwait(false))
        {
            var html = await renderer
                .Dispatcher.InvokeAsync(async () =>
                    (await renderer.RenderComponentAsync(root, parameters).ConfigureAwait(false)).ToHtmlString()
                )
                .ConfigureAwait(false);
            return Encoding.UTF8.GetBytes(html);
        }
    }
}
