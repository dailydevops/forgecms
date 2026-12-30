namespace NetEvolve.ForgeCMS.Tests.Integration.DynamicSlots;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>A slot marked as per-request is rendered on every request while the cached page is reused (FR-46).</summary>
public class DynamicSlotTests
{
    internal static void Register(IServiceCollection services)
    {
        _ = services.AddSingleton<DynamicStamp>();
        _ = services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<Footer, DynamicFooter>()));
        _ = services.Configure<DynamicSlotOptions>(o => o.Slots.Add(typeof(Footer)));
    }

    private static string[] Snapshot(List<string> reads)
    {
        lock (reads)
        {
            return [.. reads];
        }
    }

    private static Task<RoutingHost> StartAsync(CancellationToken ct) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: Register,
            cancellationToken: ct
        );

    [Test]
    public async Task Request_ReusesTheCachedPage_AndRendersTheDynamicSlotAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var first = await host.GetAsync("/about", cancellationToken: ct);
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
        _ = await Assert.That(first.Body).Contains("stamp:1:").And.DoesNotContain("forge:dynamic");
        _ = await Assert.That(second.Body).Contains("stamp:2:").And.DoesNotContain("forge:dynamic");
    }

    [Test]
    public async Task Request_FillsAFooterWithoutReadingTheContentItemAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);
        var reads = new List<string>();
        host.Parts.CountingStore.Fault = path =>
        {
            lock (reads)
            {
                reads.Add(path.Value);
            }

            return null;
        };
        _ = await host.GetAsync("/about", cancellationToken: ct);
        _ = await Assert.That(Snapshot(reads)).Contains("pages/about.md");
        lock (reads)
        {
            reads.Clear();
        }

        _ = await host.GetAsync("/about", cancellationToken: ct);

        // Only the model of the dynamic slot is rebuilt: the item of the page and its Markdown are not touched.
        _ = await Assert.That(Snapshot(reads)).DoesNotContain("pages/about.md");
    }

    [Test]
    public async Task Request_AnswersWithAnETagOfTheFilledBody_AndNoSharedCaching(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var first = await host.GetAsync("/about", cancellationToken: ct);
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(first.Headers.ETag.ToString()).IsNotEqualTo(second.Headers.ETag.ToString());
        _ = await Assert.That(first.Headers.CacheControl.ToString()).IsEqualTo("private, no-cache");
    }

    [Test]
    public async Task Request_WithAMatchingETag_AnswersNotModified(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            services: s =>
            {
                Register(s);
                // The fill is constant here, so the body and its ETag do not change.
                _ = s.AddSingleton(new DynamicStamp());
                _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<Footer, ConstantFooter>()));
            },
            cancellationToken: ct
        );
        var first = await host.GetAsync("/about", cancellationToken: ct);
        var etag = first.Headers.ETag.ToString();

        var second = await host.GetAsync("/about", headers: h => h.IfNoneMatch = etag, cancellationToken: ct);

        _ = await Assert.That(second.Status).IsEqualTo(304);
    }

    [Test]
    public async Task Request_OfAnotherPage_FillsTheSlotWithTheModelOfThatPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<article class=\"page\">");
        _ = await Verify(response.Body, "html");
    }

    [Test]
    public async Task Request_WithoutDynamicSlots_IsUnchanged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            cancellationToken: ct
        );

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Headers.CacheControl.ToString()).StartsWith("public, max-age=");
    }
}
