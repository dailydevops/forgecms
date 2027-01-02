namespace NetEvolve.ForgeCMS.Rendering;

using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Telemetry;

/// <summary>Runs <see cref="HtmlRenderer"/> on the root slot <see cref="SiteLayout"/>.</summary>
internal sealed partial class PageRenderer(
    PageModelBuilder builder,
    IServiceProvider services,
    ILoggerFactory loggers,
    IContentDiagnosticsSink? sink = null,
    ForgeCmsMeters? meters = null,
    ForgeCmsActivities? activities = null,
    DynamicSlotSet? dynamicSlots = null
) : IPageRenderer
{
    public ValueTask<byte[]> RenderAsync(RenderTarget target, CancellationToken ct) => RenderAsync(target, true, ct);

    public ValueTask<byte[]> RenderPlainAsync(RenderTarget target, CancellationToken ct) =>
        RenderAsync(target, false, ct);

    // The whole render (the document branch and the export included) is one measurement; a failure is recorded as such and rethrown unchanged.
    private async ValueTask<byte[]> RenderAsync(RenderTarget target, bool withProvider, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var started = meters?.BeginRender() ?? 0;
        var activity = activities?.Start(ForgeCmsActivities.Spans.PageRender);
        var kind = ForgeCmsMeters.Tags.TargetOf(target);
        try
        {
            var bytes = await RenderCoreAsync(target, withProvider, ct).ConfigureAwait(false);
            EnsureWithinBound(target, bytes);
            meters?.EndRender(started, target, true);
            activities?.Stop(activity, kind, ForgeCmsMeters.Tags.Success);
            return bytes;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A cancelled render is not a failure of the page.
            meters?.EndRender(started, target, false);
            activities?.Stop(activity, kind, ForgeCmsMeters.Tags.Failure, error: true);
            throw;
        }
        catch (OperationCanceledException)
        {
            activities?.Stop(activity, kind);
            throw;
        }
    }

    private async ValueTask<byte[]> RenderCoreAsync(RenderTarget target, bool withProvider, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (target is DocumentTarget document)
        {
            return await RenderDocumentAsync(document.Document, ct).ConfigureAwait(false);
        }

        var warnings = target is ContentTarget content ? new RenderWarnings(content.Route.Path.Value) : null;
        // Output that leaves the process (the export) carries no search form.
        var model = await builder.BuildAsync(target, ct, warnings, withSearch: withProvider).ConfigureAwait(false);
        var parameters = ParameterView.FromDictionary(
            new Dictionary<string, object?>
            {
                [nameof(ForgeTemplate.Slot)] = typeof(SiteLayout),
                [nameof(ForgeTemplate.Model)] = model,
            }
        );

        var root = (withProvider ? services.GetService<IRootComponentProvider>()?.Root : null) ?? typeof(ForgeTemplate);
        // A dynamic slot leaves a placeholder in the page; the request fills it (see DynamicSlotFiller).
        var renderer = new HtmlRenderer(
            dynamicSlots is { IsEmpty: false } ? new PlaceholderServices(services, dynamicSlots) : services,
            loggers
        );
        await using (renderer.ConfigureAwait(false))
        {
            var html = await renderer
                .Dispatcher.InvokeAsync(async () =>
                    // ToHtmlString() asserts the renderer's dispatcher; ConfigureAwait(false) would resume it on a thread-pool thread when the render completes asynchronously (#562).
                    (await renderer.RenderComponentAsync(root, parameters).ConfigureAwait(true)).ToHtmlString()
                )
                .ConfigureAwait(false);
            Report(warnings);
            return Encoding.UTF8.GetBytes(html);
        }
    }

    // A document has no layout and no root component provider: nothing but the slot, rendered as it is.
    private async ValueTask<byte[]> RenderDocumentAsync(DocumentDefinition document, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (services.GetRequiredService<IForgeTemplateResolver>().Resolve(document.Slot) is null)
        {
            throw new ContentNotFoundException("No component is registered for the slot of the document.");
        }

        var model = await document.CreateModel(services, ct).ConfigureAwait(false);
        var parameters = ParameterView.FromDictionary(
            new Dictionary<string, object?>
            {
                [nameof(ForgeTemplate.Slot)] = document.Slot,
                [nameof(ForgeTemplate.Model)] = model,
            }
        );
        var renderer = new HtmlRenderer(services, loggers);
        await using (renderer.ConfigureAwait(false))
        {
            var text = await renderer
                .Dispatcher.InvokeAsync(async () =>
                    (
                        // Dispatcher-bound on purpose, see #562.
                        await renderer.RenderComponentAsync<ForgeTemplate>(parameters).ConfigureAwait(true)
                    ).ToHtmlString()
                )
                .ConfigureAwait(false);
            return Encoding.UTF8.GetBytes(text);
        }
    }

    // The same bound as the export; the request answers 500 and is not cached.
    private void EnsureWithinBound(RenderTarget target, byte[] bytes)
    {
        if (bytes.Length <= StaticExporter.MaxFileBytes)
        {
            return;
        }

        // A search or not-found target has no confirmed address; its request path and query are never logged here.
        var address = target is DocumentTarget document
            ? document.Document.Address
            : target.ViewAddress ?? ForgeCmsMeters.Tags.TargetOf(target);
        LogOutputTooLarge(loggers.CreateLogger<PageRenderer>(), LogText.Clean(address), StaticExporter.MaxFileBytes);
        throw new InvalidOperationException("The rendered output is larger than the allowed size.");
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The output of '{Address}' is larger than {Limit} bytes and is not served."
    )]
    private static partial void LogOutputTooLarge(ILogger logger, string address, int limit);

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
