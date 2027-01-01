namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>A body too large for one circuit message arrives in parts (issue #640).</summary>
public class ContentEditPageLargeBodyTests
{
    private static Task PartAsync(
        IRenderedComponent<ContentEditPage> cut,
        string? text,
        bool first = false,
        bool last = false
    ) =>
        cut.Find("[data-forge-editor]")
            .TriggerEventAsync(
                "onforgebody",
                new BodyPartEventArgs
                {
                    First = first,
                    Last = last,
                    Text = text,
                }
            );

    private static async Task<(ContentItem Seeded, IRenderedComponent<ContentEditPage> Cut)> OpenAsync(
        ContentTestHost host
    )
    {
        var seeded = await host.SeedAsync("long", "Long");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/long.md").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        return (seeded, cut);
    }

    private static async Task<string> StoredBodyAsync(ContentTestHost host, ContentItem item) =>
        (await host.Store.GetAsync(item.Path, default))!.Body;

    [Test]
    public async Task Parts_AreJoinedAndSaved()
    {
        using var host = new ContentTestHost();
        var (seeded, cut) = await OpenAsync(host);

        await PartAsync(cut, "abandoned", first: true);
        await PartAsync(cut, "one ", first: true);
        await PartAsync(cut, "two ");
        await PartAsync(cut, "three", last: true);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("one two three");
    }

    [Test]
    public async Task BodyAboveTheLimit_IsNotSaved_UntilItIsShortened()
    {
        using var host = new ContentTestHost();
        var (seeded, cut) = await OpenAsync(host);

        await PartAsync(cut, new string('a', 600_000), first: true);
        await PartAsync(cut, new string('a', 400_001), last: true);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("Body");
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("1,000,000");

        await cut.Find("#body").InputAsync(new ChangeEventArgs { Value = "short" });
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("short");
    }

    [Test]
    public async Task UnfinishedBody_IsNotSaved_UntilACompleteOneArrives()
    {
        using var host = new ContentTestHost();
        var (seeded, cut) = await OpenAsync(host);

        await PartAsync(cut, "half of it", first: true);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("Body");
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("did not arrive completely");

        await PartAsync(cut, "all of it", first: true, last: true);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("all of it");
    }

    [Test]
    public async Task PartWithoutAFirstOne_IsIgnored()
    {
        using var host = new ContentTestHost();
        var (seeded, cut) = await OpenAsync(host);

        await PartAsync(cut, "tail of a dropped transfer", last: true);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("Body");
    }

    [Test]
    public async Task MissingText_CountsAsEmpty()
    {
        using var host = new ContentTestHost();
        var (seeded, cut) = await OpenAsync(host);

        await PartAsync(cut, null, first: true);
        await PartAsync(cut, "rest", last: true);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo("rest");

        await cut.Find("#body").InputAsync(new ChangeEventArgs { Value = null });
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredBodyAsync(host, seeded)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task PartsForAReadOnlyItem_AreIgnored()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, "author-1");
        _ = await host.SeedAsync("foreign", "other-2");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/foreign.md")
        );
        var nav = host.Context.Services.GetRequiredService<NavigationManager>();

        await PartAsync(cut, "crafted", first: true);
        nav.NavigateTo("/elsewhere");

        _ = await Assert.That(nav.Uri).IsEqualTo("http://localhost/elsewhere");
    }

    [Test]
    [Arguments(10)]
    [Arguments(1_000_001)]
    public async Task BodyThatDidNotArrive_CountsAsUnsavedChange(int length)
    {
        using var host = new ContentTestHost();
        var (_, cut) = await OpenAsync(host);
        var nav = host.Context.Services.GetRequiredService<NavigationManager>();

        await PartAsync(cut, new string('a', length), first: true);
        nav.NavigateTo("/elsewhere");

        _ = await Assert.That(nav.Uri).DoesNotContain("elsewhere");
        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("unsaved changes");
    }

    [Test]
    public async Task Overwrite_WithAnUnfinishedBody_IsRefused()
    {
        using var host = new ContentTestHost();
        var (seeded, cut) = await OpenAsync(host);
        _ = await host.Store.SaveAsync(seeded with { Title = "Theirs" }, seeded.Version, default);
        await cut.Find("#title").InputAsync(new ChangeEventArgs { Value = "Mine" });
        await cut.Find("form").SubmitAsync();

        await PartAsync(cut, "half of it", first: true);
        await cut.FindAll("button").Single(b => b.TextContent == "Overwrite").ClickAsync();
        await cut.FindAll("button").Single(b => b.TextContent == "Yes, overwrite").ClickAsync();

        _ = await Assert.That((await host.Store.GetAsync(seeded.Path, default))!.Title).IsEqualTo("Theirs");
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("did not arrive completely");
    }
}
