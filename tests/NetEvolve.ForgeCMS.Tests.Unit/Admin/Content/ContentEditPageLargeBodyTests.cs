namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;

/// <summary>A body too large for one circuit message arrives in parts (issue #640).</summary>
public class ContentEditPageLargeBodyTests
{
    private static Task PartAsync(
        IRenderedComponent<ContentEditPage> cut,
        string text,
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
}
