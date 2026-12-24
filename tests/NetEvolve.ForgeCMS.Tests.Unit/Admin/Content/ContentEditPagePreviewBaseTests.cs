namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Admin.Content;

public class ContentEditPagePreviewBaseTests
{
    private static void Use(ContentTestHost host, IContentRouteIndex? index)
    {
        _ = host.Context.Services.RemoveAll<IContentRouteIndex>();
        if (index is not null)
        {
            _ = host.Context.Services.AddSingleton(index);
        }
    }

    private static IRenderedComponent<ContentEditPage> RenderEdit(ContentTestHost host) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static string Srcdoc(IRenderedComponent<ContentEditPage> cut) => cut.Find("iframe").GetAttribute("srcdoc")!;

    [Test]
    public async Task Preview_UsesTheAddressOfTheItemAsBase()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        Use(host, StubRouteIndex.Create("/blog/a", "/blog/"));

        _ = await Assert.That(Srcdoc(RenderEdit(host))).IsEqualTo("<base href=\"http://localhost/blog/a\">text");
    }

    [Test]
    public async Task Preview_ItemWithoutAddress_UsesTheOverviewOfTheCollection()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        Use(host, StubRouteIndex.Create(null, "/blog/"));

        _ = await Assert.That(Srcdoc(RenderEdit(host))).IsEqualTo("<base href=\"http://localhost/blog/\">text");
    }

    [Test]
    public async Task Preview_NewItem_UsesTheOverviewOfTheCollection()
    {
        using var host = new ContentTestHost();
        Use(host, StubRouteIndex.Create("/never/used", "/blog/"));
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        await cut.Find("#body").InputAsync(new ChangeEventArgs { Value = "typed" });
        await cut.WaitForStateAsync(() => Srcdoc(cut).Length > 0, TimeSpan.FromSeconds(5));

        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/\">typed");
    }

    [Test]
    public async Task Preview_NoAddressAndNoOverview_LeavesTheHtmlUnchanged()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        Use(host, StubRouteIndex.Create(null, null));

        _ = await Assert.That(Srcdoc(RenderEdit(host))).IsEqualTo("text");
    }

    [Test]
    public async Task Preview_WithoutRouteIndex_LeavesTheHtmlUnchanged()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        Use(host, null);

        _ = await Assert.That(Srcdoc(RenderEdit(host))).IsEqualTo("text");
    }

    [Test]
    public async Task Preview_EmptyBody_StaysEmpty()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "");
        Use(host, StubRouteIndex.Create("/blog/a", "/blog/"));

        _ = await Assert.That(Srcdoc(RenderEdit(host))).IsEqualTo(string.Empty);
    }

    [Test]
    [Arguments("//evil.test/")]
    [Arguments("javascript:alert(1)")]
    [Arguments("https://evil.test/")]
    [Arguments("blog/relative")]
    [Arguments("")]
    public async Task Preview_AddressThatIsNotSiteAbsolute_IsNotUsed(string address)
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        Use(host, StubRouteIndex.Create(address, null));

        _ = await Assert.That(Srcdoc(RenderEdit(host))).IsEqualTo("text");
    }

    [Test]
    public async Task Preview_AddressWithQuoteAndAngleBracket_IsEncoded()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        Use(host, StubRouteIndex.Create("/a\"><script>/", null));

        // The attribute value of the frame is decoded by the parser; the base element inside must have it encoded once more.
        _ = await Assert
            .That(Srcdoc(RenderEdit(host)))
            .IsEqualTo("<base href=\"http://localhost/a&quot;&gt;&lt;script&gt;/\">text");
    }

    [Test]
    public async Task Preview_BaseSurvivesTheDebouncedRefresh()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "old");
        Use(host, StubRouteIndex.Create("/blog/a", null));
        var cut = RenderEdit(host);

        await cut.Find("#body").InputAsync(new ChangeEventArgs { Value = "new" });
        await cut.WaitForStateAsync(
            () => Srcdoc(cut).EndsWith("new", StringComparison.Ordinal),
            TimeSpan.FromSeconds(5)
        );

        _ = await Assert.That(Srcdoc(cut)).IsEqualTo("<base href=\"http://localhost/blog/a\">new");
    }
}
