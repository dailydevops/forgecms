namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class FailureTests
{
    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(), pages ?? StandardSite.Pages(), cancellationToken: ct);

    [Test]
    public async Task RenderException_Answers500WithoutDetailsAndNoStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingStore.Fault = _ => new InvalidOperationException("secret connection string");

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That(response.Body).IsEmpty();
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Header("ETag")).IsEmpty();
        var error = host.Parts.Logs.Entries.Single(e => e.Level == LogLevel.Error);
        _ = await Assert.That(error.Exception?.Message).IsEqualTo("secret connection string");
        _ = await Assert.That(error.Message).Contains("/about");
    }

    [Test]
    public async Task RenderException_IsNeverCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingStore.Fault = _ => new InvalidOperationException("boom");
        _ = await host.GetAsync("/about", cancellationToken: ct);
        host.Parts.CountingStore.Fault = null;

        var recovered = await host.GetAsync("/about", cancellationToken: ct);
        var again = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(recovered.Status).IsEqualTo(200);
        _ = await Assert.That(again.Status).IsEqualTo(200);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task RenderException_OfTheNotFoundPage_Answers500(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingStore.Fault = _ => new InvalidOperationException("boom");

        var response = await host.GetAsync("/nothing", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
    }

    [Test]
    public async Task ContentRemovedAfterTheIndexLooked_Answers404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        var item = (
            await host.Parts.Store.GetAsync(
                new NetEvolve.ForgeCMS.Abstractions.Content.ContentPath("pages/about.md"),
                ct
            )
        )!;
        await host.Parts.Store.DeleteAsync(item.Path, item.Version!.Value, ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).Contains("<h1>Not found</h1>");
    }

    [Test]
    public async Task Log_RequestValues_AreSanitizedAndLimited(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var longName = "pages/" + new string('x', 400) + ".md";
        await using var host = await StartAsync([new SeedPage(longName, "Long", "x")], ct);
        host.Parts.CountingStore.Fault = _ => new InvalidOperationException("boom");
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("/x\r\nFORGED level=Critical \u2028 line", false));

        _ = await host.GetAsync("/" + new string('x', 400), cancellationToken: ct);
        _ = await host.GetAsync("/old", cancellationToken: ct);

        var messages = host.Parts.Logs.Entries.Where(e => e.Level >= LogLevel.Warning).Select(e => e.Message).ToList();
        _ = await Assert.That(messages).IsNotEmpty();
        foreach (var message in messages)
        {
            _ = await Assert.That(message.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029')).IsFalse();
            _ = await Assert.That(message.Length).IsLessThan(600);
        }

        _ = await Assert
            .That(messages.Any(m => m.Contains("FORGED level=Critical", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert.That(messages.Any(m => m.Contains(new string('x', 250), StringComparison.Ordinal))).IsFalse();
    }
}
