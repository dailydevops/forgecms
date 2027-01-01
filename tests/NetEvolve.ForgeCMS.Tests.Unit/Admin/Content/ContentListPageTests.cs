namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.FlatFile.Content;

public class ContentListPageTests
{
    private static IRenderedComponent<ContentListPage> Render(ContentTestHost host, string collection = "blog") =>
        host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, collection));

    [Test]
    public async Task Render_UnknownCollection_ShowsNotFound()
    {
        using var host = new ContentTestHost();

        var cut = Render(host, "nope");

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("Collection not found.");
    }

    [Test]
    public async Task Render_Empty_ShowsMessage()
    {
        using var host = new ContentTestHost();

        var cut = Render(host);

        _ = await Assert.That(cut.Markup).Contains("No items.");
    }

    [Test]
    public async Task Render_ShowsItemsInCollectionSortWithDraftMarkerAndEditLink()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("b", "Bravo");
        _ = await host.SeedAsync("a", "Alpha", draft: true);

        var cut = Render(host);

        var rows = cut.FindAll("tbody tr");
        _ = await Assert.That(rows.Count).IsEqualTo(2);
        _ = await Assert.That(rows[0].QuerySelector("a")!.TextContent).IsEqualTo("Alpha");
        _ = await Assert.That(rows[0].TextContent).Contains("Draft");
        _ = await Assert.That(rows[1].TextContent).Contains("Published");
        _ = await Assert
            .That(rows[0].QuerySelector("a")!.GetAttribute("href"))
            .IsEqualTo("http://localhost/content/blog/edit/blog/a.md");
        _ = await Assert
            .That(cut.FindAll("a").Any(a => a.GetAttribute("href") == "http://localhost/content/blog/new"))
            .IsTrue();
    }

    [Test]
    public async Task Filter_MatchesTitleAndPath_AndDraftsOnly()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("one", "Alpha");
        _ = await host.SeedAsync("two", "Bravo", draft: true);
        var cut = Render(host);

        await cut.Find("#filter").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "alp" });
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);

        await cut.Find("#filter").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "two" });
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);

        await cut.Find("#filter")
            .InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = string.Empty });
        await cut.Find("#drafts-only")
            .ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);
        _ = await Assert.That(cut.Find("tbody tr").TextContent).Contains("Bravo");

        await cut.Find("#filter").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "zzz" });
        _ = await Assert.That(cut.Markup).Contains("No items.");
    }

    [Test]
    public async Task Paging_ShowsTwentyPerPage()
    {
        using var host = new ContentTestHost();
        for (var i = 0; i < 45; i++)
        {
            _ = await host.SeedAsync($"p{i:00}", $"Post {i:00}");
        }

        var cut = Render(host);
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(20);
        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 1 of 3");
        _ = await Assert.That(cut.FindAll("nav button")[0].HasAttribute("disabled")).IsTrue();

        await cut.FindAll("nav button")[1].ClickAsync();
        await cut.FindAll("nav button")[1].ClickAsync();
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(5);
        _ = await Assert.That(cut.FindAll("nav button")[1].HasAttribute("disabled")).IsTrue();

        await cut.FindAll("nav button")[0].ClickAsync();
        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 2 of 3");
    }

    [Test]
    public async Task Load_MoreThanOneLoadPage_ReadsAll()
    {
        using var host = new ContentTestHost();
        for (var i = 0; i < 205; i++)
        {
            _ = await host.SeedAsync($"p{i:000}", $"Post {i:000}");
        }

        var cut = Render(host);

        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 1 of 11");
    }

    [Test]
    public async Task ToggleDraft_SavesThroughCommand_AndUpdatesMarker()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = Render(host);

        await cut.Find("tbody button").ClickAsync();

        _ = await Assert.That(cut.Find("tbody tr").TextContent).Contains("Draft");
        var stored = await host.Store.GetAsync(new ContentPath("blog/a.md"), default);
        _ = await Assert.That(stored!.Draft).IsTrue();
        await cut.Find("tbody button").ClickAsync();
        _ = await Assert.That(cut.Find("tbody tr").TextContent).Contains("Published");
    }

    [Test]
    public async Task ToggleDraft_FlatFileStore_KeepsTheBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = Directory.CreateTempSubdirectory("forgecms-list-");
        try
        {
            var file = Path.Combine(root.CreateSubdirectory("blog").FullName, "a.md");
            await File.WriteAllTextAsync(file, "---\ntitle: Alpha\n---\nKeep me\n", ct);
            using var host = new ContentTestHost();
            using var store = new FlatFileContentStore(
                new PathGuard(root.FullName),
                new FakeSiteConfigurationProvider(),
                Options.Create(new FlatFileOptions()),
                NullLogger<FlatFileContentStore>.Instance
            );
            _ = host.Context.Services.AddSingleton<IContentStore>(store);
            var cut = Render(host);

            await cut.Find("tbody button").ClickAsync();

            var stored = await store.GetAsync(new ContentPath("blog/a.md"), ct);
            _ = await Assert.That(stored!.Draft).IsTrue();
            _ = await Assert.That(stored.Body).Contains("Keep me");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    public async Task ToggleDraft_StaleVersion_ShowsChangedMessage()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = Render(host);
        _ = await host.Store.SaveAsync(
            seeded with
            {
                Title = "Other",
                Version = seeded.Version,
            },
            seeded.Version,
            default
        );

        await cut.Find("tbody button").ClickAsync();

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("changed by someone else");
        _ = await Assert.That(cut.Find("tbody tr a").TextContent).IsEqualTo("Other");
    }

    [Test]
    public async Task ToggleDraft_DeletedMeanwhile_ShowsGoneMessage()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = Render(host);
        await host.Store.DeleteAsync(seeded.Path, seeded.Version!.Value, default);

        await cut.Find("tbody button").ClickAsync();

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("no longer exists");
    }

    [Test]
    [Arguments("deleted", "was deleted")]
    [Arguments("gone", "no longer exists")]
    public async Task Status_FromQuery_IsShown(string status, string expected)
    {
        using var host = new ContentTestHost();
        host.Context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>()
            .NavigateTo($"/content/blog?status={status}");

        var cut = Render(host);

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains(expected);
    }

    [Test]
    public async Task ParametersChange_SameCollection_DoesNotReload_OtherCollection_Does()
    {
        using var host = new ContentTestHost();
        var cut = Render(host);

        cut.Render(p => p.Add(c => c.Collection, "blog"));
        cut.Render(p => p.Add(c => c.Collection, "nope"));

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("Collection not found.");
    }

    [Test]
    public async Task LiveRegion_ExistsBeforeAnyChange_AndIsEmpty()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");

        var cut = Render(host);

        var region = cut.Find("[role=status]");
        _ = await Assert.That(region.GetAttribute("aria-live")).IsNull();
        _ = await Assert.That(region.TextContent).IsEqualTo(string.Empty);
        _ = await Assert.That(cut.FindAll("[role=status]").Count).IsEqualTo(1);
    }

    [Test]
    public async Task Filter_AnnouncesResultCount_IncludingZero()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("one", "Alpha");
        _ = await host.SeedAsync("two", "Bravo");
        var cut = Render(host);

        await cut.Find("#filter").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "alp" });
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("1 item found.");

        await cut.Find("#filter").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "zzz" });
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("0 items found.");
    }

    [Test]
    public async Task DraftsOnly_AnnouncesResultCount()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("one", "Alpha");
        _ = await host.SeedAsync("two", "Bravo", draft: true);
        var cut = Render(host);

        await cut.Find("#drafts-only")
            .ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });

        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("1 item found.");
    }

    [Test]
    public async Task Paging_AnnouncesPage()
    {
        using var host = new ContentTestHost();
        for (var i = 0; i < 45; i++)
        {
            _ = await host.SeedAsync($"p{i:00}", $"Post {i:00}");
        }

        var cut = Render(host);
        await cut.FindAll("nav button")[1].ClickAsync();
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("Page 2 of 3");

        await cut.FindAll("nav button")[0].ClickAsync();
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("Page 1 of 3");
    }

    [Test]
    public async Task ToggleDraft_AnnouncesSuccess_AsText()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "<b>Alpha</b>");
        var cut = Render(host);

        await cut.Find("tbody button").ClickAsync();
        var region = cut.Find("[role=status]");
        _ = await Assert.That(region.TextContent).IsEqualTo("<b>Alpha</b> is now a draft.");
        _ = await Assert.That(region.QuerySelector("b")).IsNull();

        await cut.Find("tbody button").ClickAsync();
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("<b>Alpha</b> is now published.");
    }

    private static string? LastFocusedId(ContentTestHost host) =>
        host
            .Context.JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((Microsoft.AspNetCore.Components.ElementReference)i.Arguments[0]!).Id)
            .LastOrDefault();

    private static string? RefId(AngleSharp.Dom.IElement element) => element.GetAttribute("blazor:elementReference");

    // The reference id is only present on the first render of an element, so read it before any later diff.
    private static async Task<(IRenderedComponent<ContentListPage> Cut, string?[] ButtonIds)> DraftsOnlyAsync(
        ContentTestHost host
    )
    {
        var cut = Render(host);
        var ids = cut.FindAll("tbody button").Select(RefId).ToArray();
        await cut.Find("#drafts-only")
            .ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });
        return (cut, ids);
    }

    [Test]
    public async Task Unpublish_RowDisappears_FocusMovesToFollowingRow()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", draft: true);
        _ = await host.SeedAsync("b", "Bravo", draft: true);
        _ = await host.SeedAsync("c", "Charlie", draft: true);
        var (cut, ids) = await DraftsOnlyAsync(host);

        await cut.FindAll("tbody button")[1].ClickAsync();

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(2);
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(ids[2]);
        _ = await Assert.That(ids[2]).IsNotNull();
    }

    [Test]
    public async Task Publish_LastRowDisappears_FocusMovesToNewLastRow()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", draft: true);
        _ = await host.SeedAsync("b", "Bravo", draft: true);
        var (cut, ids) = await DraftsOnlyAsync(host);

        await cut.FindAll("tbody button")[1].ClickAsync();

        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(ids[0]);
        _ = await Assert.That(ids[0]).IsNotNull();
    }

    [Test]
    public async Task Publish_OnlyRowDisappears_FocusMovesToFilterInput()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", draft: true);
        var cut = Render(host);
        var filterId = RefId(cut.Find("#filter"));
        await cut.Find("#drafts-only")
            .ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });

        await cut.Find("tbody button").ClickAsync();

        _ = await Assert.That(cut.Markup).Contains("No items.");
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(filterId);
        _ = await Assert.That(filterId).IsNotNull();
    }

    [Test]
    public async Task Toggle_RowStaysVisible_FocusIsNotMoved()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = Render(host);

        await cut.Find("tbody button").ClickAsync();

        _ = await Assert.That(LastFocusedId(host)).IsNull();
    }

    [Test]
    public async Task Filter_SingleResult_UsesSingularText()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = Render(host);

        await cut.Find("#filter").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "alp" });

        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("1 item found.");
    }
}
