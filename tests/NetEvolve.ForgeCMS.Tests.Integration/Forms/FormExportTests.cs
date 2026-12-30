namespace NetEvolve.ForgeCMS.Tests.Integration.Forms;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The static export refuses a page with a form, even when the page is listed as exportable (FR-47).</summary>
public class FormExportTests
{
    private static Task<ExportHost> StartAsync(Action<DynamicSlotOptions>? slots, CancellationToken ct) =>
        ExportHost.StartStandardAsync(
            pages: [.. StandardSite.Pages(), FormHost.ContactPage],
            configureServices: (s, parts) =>
            {
                FormHost.Register(s);
                if (slots is not null)
                {
                    _ = s.Configure(slots);
                }
            },
            cancellationToken: ct
        );

    [Test]
    public async Task Export_OfAPageWithAForm_FailsForThatPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(null, ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/contact");
        _ = await Assert.That(result.Exported).DoesNotContain("/contact");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "contact", "index.html"))).IsFalse();
    }

    [Test]
    public async Task Export_OfAnExportablePathWithAForm_StillFails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(o => o.ExportablePaths.Add("/contact"), ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/contact");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "contact", "index.html"))).IsFalse();
    }

    [Test]
    public async Task Export_WhenTheContentSlotIsDynamic_StillRefusesTheForm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            o =>
            {
                o.Slots.Add(typeof(PageLayout));
                o.ExportablePaths.Add("/contact");
            },
            ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/contact");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "contact", "index.html"))).IsFalse();
    }
}
