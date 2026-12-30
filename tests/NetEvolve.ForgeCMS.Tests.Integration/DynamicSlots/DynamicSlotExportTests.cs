namespace NetEvolve.ForgeCMS.Tests.Integration.DynamicSlots;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Tests.Integration.Export;

/// <summary>The static export refuses a page with a dynamic slot unless the page is marked exportable (FR-46).</summary>
public class DynamicSlotExportTests
{
    [Test]
    public async Task Export_OfPagesWithADynamicSlot_FailsWithTheListOfAffectedPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, _) => DynamicSlotTests.Register(s),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/about").And.Contains("/");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "about", "index.html"))).IsFalse();
        _ = await Assert.That(result.Exported).DoesNotContain("/about");
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("/about", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Export_OfAMarkedPage_WritesItWithTheSlotFilledOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, parts) =>
            {
                DynamicSlotTests.Register(s);
                _ = s.Configure<DynamicSlotOptions>(o =>
                {
                    o.ExportablePaths.Add("/about");
                    o.ExportablePaths.Add("/");
                });
            },
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).DoesNotContain("/about");
        _ = await Assert.That(result.Exported).Contains("/about");
        var html = await File.ReadAllTextAsync(Path.Combine(host.Output, "about", "index.html"), ct);
        _ = await Assert.That(html).Contains("stamp:").And.DoesNotContain("forge:dynamic");
    }
}
