namespace NetEvolve.ForgeCMS.Rendering;

using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Diagnostics;

/// <summary>Runs <see cref="HtmlRenderer"/> on the root slot <see cref="SiteLayout"/>.</summary>
internal sealed partial class PageRenderer(
    PageModelBuilder builder,
    IServiceProvider services,
    ILoggerFactory loggers,
    IContentDiagnosticsSink? sink = null
) : IPageRenderer
{
    public ValueTask<byte[]> RenderAsync(RenderTarget target, CancellationToken ct) => RenderAsync(target, true, ct);

    public ValueTask<byte[]> RenderPlainAsync(RenderTarget target, CancellationToken ct) =>
        RenderAsync(target, false, ct);

    private async ValueTask<byte[]> RenderAsync(RenderTarget target, bool withProvider, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var warnings = target is ContentTarget content ? new RenderWarnings(content.Route.Path.Value) : null;
        var model = await builder.BuildAsync(target, ct, warnings).ConfigureAwait(false);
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
            Report(warnings);
            return Encoding.UTF8.GetBytes(html);
        }
    }

    // The warnings of a page replace those of its last render; a sink that fails never fails the page.
    private void Report(RenderWarnings? warnings)
    {
        if (warnings is null || sink is null)
        {
            return;
        }

        try
        {
            sink.ReplaceForSource("core.render", warnings.Path, warnings.Snapshot());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogReportFailed(loggers.CreateLogger<PageRenderer>(), ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The render warnings could not be recorded.")]
    private static partial void LogReportFailed(ILogger logger, Exception exception);
}
