namespace NetEvolve.ForgeCMS.DynamicSlots;

using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>Replaces the placeholders in a rendered page by the slots rendered for the current request.</summary>
internal sealed class DynamicSlotFiller(
    DynamicSlotSet slots,
    PageModelBuilder builder,
    IServiceProvider services,
    ILoggerFactory loggers
)
{
    /// <summary>Tells whether the bytes hold a placeholder; only then a fill is needed.</summary>
    internal static bool NeedsFill(ReadOnlySpan<byte> body) => DynamicSlotMarker.IsPresent(body);

    /// <summary>Fills every placeholder; a page without one is returned as it is. A layout slot has a search form only with <paramref name="withSearch"/>.</summary>
    internal async ValueTask<byte[]> FillAsync(
        RenderTarget target,
        byte[] body,
        CancellationToken ct,
        bool withSearch = true
    )
    {
        ct.ThrowIfCancellationRequested();
        if (!NeedsFill(body))
        {
            return body;
        }

        var html = Encoding.UTF8.GetString(body);
        foreach (var slot in slots.Slots)
        {
            var marker = DynamicSlotMarker.Of(slot);
            if (!html.Contains(marker, StringComparison.Ordinal))
            {
                continue;
            }

            var model = await builder.BuildSlotAsync(slot, target, withSearch, ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"The model of the dynamic slot '{slot.Name}' cannot be rebuilt for this page; only the layout parts and the content slot of a page can be dynamic."
                );
            html = html.Replace(marker, await RenderAsync(slot, model).ConfigureAwait(false), StringComparison.Ordinal);
        }

        // Forms follow the slots: a dynamic content slot can hold the placeholder of a form. Only a request fills forms.
        if (withSearch && services.GetService<FormFiller>() is { } forms)
        {
            html = await forms.FillAsync(html, RenderAsync, ct).ConfigureAwait(false);
        }

        return Encoding.UTF8.GetBytes(html);
    }

    private async ValueTask<string> RenderAsync(Type slot, ForgeModel model)
    {
        var parameters = ParameterView.FromDictionary(
            new Dictionary<string, object?>
            {
                [nameof(ForgeTemplate.Slot)] = slot,
                [nameof(ForgeTemplate.Model)] = model,
            }
        );
        var renderer = new HtmlRenderer(services, loggers);
        await using (renderer.ConfigureAwait(false))
        {
            return await renderer
                .Dispatcher.InvokeAsync(async () =>
                    (
                        // ToHtmlString() asserts the renderer's dispatcher; ConfigureAwait(false) would resume it on a thread-pool thread when the render completes asynchronously (#562).
                        await renderer.RenderComponentAsync<ForgeTemplate>(parameters).ConfigureAwait(true)
                    ).ToHtmlString()
                )
                .ConfigureAwait(false);
        }
    }
}
