namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Admin.Content;

public class ContentEditPagePreviewReadyTests
{
    private static StubRouteIndex Use(
        ContentTestHost host,
        string? address,
        string? overview,
        Func<CancellationToken, Task>? gate = null
    )
    {
        _ = host.Context.Services.RemoveAll<IContentRouteIndex>();
        var index = StubRouteIndex.Create(address, overview);
        ((StubRouteIndex)(object)index).Gate = gate;
        _ = host.Context.Services.AddSingleton(index);
        return (StubRouteIndex)(object)index;
    }

    private static GatedContentStore Gate(ContentTestHost host, Func<CancellationToken, Task>? gate)
    {
        _ = host.Context.Services.RemoveAll<IContentStore>();
        var store = new GatedContentStore(host.Store) { Gate = gate };
        _ = host.Context.Services.AddSingleton<IContentStore>(store);
        return store;
    }

    private static IRenderedComponent<ContentEditPage> RenderEdit(ContentTestHost host, string slug = "a") =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog")
                .Add(c => c.Path, $"blog/{slug}.md")
                .Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static string? Srcdoc(IRenderedComponent<ContentEditPage> cut) =>
        cut.FindAll("iframe") is [var frame] ? frame.GetAttribute("srcdoc") : null;

    [Test]
    public async Task EveryRender_WithAKnownAddress_NeverHasHtmlWithoutBase(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        using var storeGate = new TestGate();
        using var indexGate = new TestGate();
        _ = Gate(host, storeGate.WaitAsync);
        _ = Use(host, "/blog/a", "/blog/", indexGate.WaitAsync);
        var seen = new List<string?>();

        var cut = RenderEdit(host);
        seen.Add(Srcdoc(cut)); // while the store read is pending
        storeGate.Open();
        await Task.Delay(50, ct); // the lookup of the address is pending
        seen.Add(Srcdoc(cut));
        indexGate.Open();
        await cut.WaitForStateAsync(() => Srcdoc(cut) is { Length: > 0 }, TimeSpan.FromSeconds(5));
        seen.Add(Srcdoc(cut));

        _ = await Assert
            .That(
                seen.Where(s => !string.IsNullOrEmpty(s))
                    .All(s => s!.StartsWith("<base href=\"http://localhost/blog/a\">", StringComparison.Ordinal))
            )
            .IsTrue();
        _ = await Assert.That(seen[^1]).IsEqualTo("<base href=\"http://localhost/blog/a\">text");
    }

    [Test]
    public async Task Preview_UntilTheBaseLookupFinished_HasNoFrameButTheHeading(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        using var indexGate = new TestGate();
        _ = Use(host, "/blog/a", null, indexGate.WaitAsync);

        var cut = RenderEdit(host);
        await Task.Delay(50, ct);

        _ = await Assert.That(cut.FindAll("iframe").Count).IsEqualTo(0);
        _ = await Assert.That(cut.FindAll("#preview-title").Count).IsEqualTo(1);

        indexGate.Open();
        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/a\">text");
    }

    [Test]
    public async Task Preview_UntilTheItemIsLoaded_HasNoFrame(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        using var storeGate = new TestGate();
        _ = Gate(host, storeGate.WaitAsync);
        _ = Use(host, "/blog/a", null);

        var cut = RenderEdit(host);
        await Task.Delay(50, ct);
        _ = await Assert.That(cut.FindAll("iframe").Count).IsEqualTo(0);

        storeGate.Open();
        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/a\">text");
    }

    [Test]
    [Arguments(null, null, "text")]
    [Arguments("//evil.test/", null, "text")]
    [Arguments("https://evil.test/", null, "text")]
    public async Task Preview_WithoutUsableAddress_ShowsTheFrameWithoutBase(
        string? address,
        string? overview,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        _ = Use(host, address, overview);

        var cut = RenderEdit(host);

        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo(expected);
    }

    [Test]
    public async Task Preview_WithoutRouteIndex_ShowsTheFrameWithoutBase(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        _ = host.Context.Services.RemoveAll<IContentRouteIndex>();

        var cut = RenderEdit(host);

        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("text");
    }

    [Test]
    public async Task Preview_EmptyBody_ShowsTheFrameWithEmptySrcdocAfterTheLookup(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "");
        using var indexGate = new TestGate();
        _ = Use(host, "/blog/a", null, indexGate.WaitAsync);

        var cut = RenderEdit(host);
        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));

        _ = await Assert.That(Srcdoc(cut)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Preview_NewItem_HasTheFrameWithEmptySrcdocFromTheStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        using var indexGate = new TestGate();
        _ = Use(host, "/never/used", "/blog/", indexGate.WaitAsync);

        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        _ = await Assert.That(Srcdoc(cut)).IsEqualTo(string.Empty);

        await cut.Find("#body").InputAsync(new ChangeEventArgs { Value = "typed" });
        await cut.WaitForStateAsync(() => Srcdoc(cut) is { Length: > 0 }, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/\">typed");
    }

    [Test]
    public async Task Preview_SwitchingTheItem_DropsTheFrameUntilTheNewLookupFinished(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "one");
        _ = await host.SeedAsync("b", "Beta", body: "two");
        var store = Gate(host, null);
        _ = Use(host, "/blog/a", null);
        var cut = RenderEdit(host);
        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/a\">one");

        using var gate = new TestGate();
        store.Gate = gate.WaitAsync;
        cut.Render(p => p.Add(c => c.Path, "blog/b.md"));

        _ = await Assert.That(cut.FindAll("iframe").Count).IsEqualTo(0);

        gate.Open();
        await cut.WaitForStateAsync(() => cut.FindAll("iframe").Count == 1, TimeSpan.FromSeconds(5));
        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/a\">two");
    }
}
