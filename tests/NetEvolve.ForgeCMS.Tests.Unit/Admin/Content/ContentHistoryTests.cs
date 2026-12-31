namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The history panel of the content editor: list, view, restore and who sees it.</summary>
public class ContentHistoryTests
{
    private const string Me = "author-1";
    private static readonly ContentPath Path = new("blog/x.md");

    private static (RoleHost Host, InMemoryContentStore Store, InMemoryContentRevisionStore Revisions) NewHost(
        string role,
        bool withRevisions = true
    )
    {
        var host = new RoleHost(role, Me);
        var revisions = new InMemoryContentRevisionStore();
        var store = new InMemoryContentStore(null, withRevisions ? revisions : null);
        _ = host.Context.Services.AddSingleton<IContentStore>(store);
        if (withRevisions)
        {
            _ = host.Context.Services.AddSingleton<IContentRevisionStore>(revisions);
        }

        return (host, store, revisions);
    }

    // Two saves: "First body" then "Second body"; the item belongs to the given owner.
    private static async Task<ContentItem> SeedAsync(InMemoryContentStore store, string owner)
    {
        var first = await store.SaveAsync(
            new ContentItem
            {
                Id = ContentId.New(),
                Collection = "blog",
                Path = Path,
                Title = "Title one",
                Draft = true,
                OwnerId = owner,
                Body = "First body",
            },
            null,
            default
        );
        return await store.SaveAsync(first with { Title = "Title two", Body = "Second body" }, first.Version, default);
    }

    private static IRenderedComponent<ContentEditPage> Edit(RoleHost host) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, Path.Value).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    [Test]
    public async Task History_ListsRevisionsNewestFirst()
    {
        var (host, store, _) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;
        _ = await SeedAsync(store, Me);

        var cut = Edit(host);

        _ = await Assert.That(cut.FindAll("#history-list li").Count).IsEqualTo(2);
        _ = await Assert.That(cut.Find("#history-title").TextContent).IsEqualTo("History");
    }

    [Test]
    public async Task History_IsAbsent_WithoutARevisionStore()
    {
        var (host, store, _) = NewHost(RoleHost.AuthorClaim, withRevisions: false);
        using var _h = host;
        _ = await SeedAsync(store, Me);

        var cut = Edit(host);

        _ = await Assert.That(cut.FindAll("#history-title")).IsEmpty();
    }

    [Test]
    public async Task History_IsAbsent_ForANewItem()
    {
        var (host, _, _) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;

        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        _ = await Assert.That(cut.FindAll("#history-title")).IsEmpty();
    }

    [Test]
    public async Task History_IsAbsent_ForAnAuthorOnAForeignItem()
    {
        var (host, store, _) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;
        _ = await SeedAsync(store, "someone-else");

        var cut = Edit(host);

        _ = await Assert.That(cut.FindAll("#history-title")).IsEmpty();
    }

    [Test]
    public async Task History_IsShown_ToAnEditorOnAForeignItem()
    {
        var (host, store, _) = NewHost(RoleHost.EditorClaim);
        using var _h = host;
        _ = await SeedAsync(store, "someone-else");

        var cut = Edit(host);

        _ = await Assert.That(cut.FindAll("#history-list li").Count).IsEqualTo(2);
    }

    [Test]
    public async Task View_ShowsTheBodyOfTheRevision()
    {
        var (host, store, revisions) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;
        _ = await SeedAsync(store, Me);
        var oldest = (await revisions.ListAsync(Path, 1, 10, default)).Items[1];
        var cut = Edit(host);

        await cut.Find($"button[data-revision='{oldest.Id}']").ClickAsync();

        _ = await Assert.That(cut.Find("#history-view pre").TextContent).IsEqualTo("First body");
        _ = await Assert.That(cut.Find("#history-view h3").TextContent).IsEqualTo("Version: Title one");
    }

    [Test]
    public async Task Restore_SavesTheOldContentAsANewRevision_ByTheActor()
    {
        var (host, store, revisions) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;
        _ = await SeedAsync(store, Me);
        var oldest = (await revisions.ListAsync(Path, 1, 10, default)).Items[1];
        var cut = Edit(host);
        await cut.Find($"button[data-revision='{oldest.Id}']").ClickAsync();

        await cut.Find("#history-restore").ClickAsync();

        var stored = (await store.GetAsync(Path, default))!;
        var page = await revisions.ListAsync(Path, 1, 10, default);
        _ = await Assert.That(stored.Body).IsEqualTo("First body");
        _ = await Assert.That(stored.Title).IsEqualTo("Title one");
        _ = await Assert.That(page.TotalCount).IsEqualTo(3);
        _ = await Assert.That(page.Items[0].AuthorId).IsEqualTo(Me);
        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo("First body");
        _ = await Assert.That(cut.FindAll("#history-list li").Count).IsEqualTo(3);
        _ = await Assert.That(cut.Find("section [role=status]").TextContent).Contains("restored");
    }

    [Test]
    public async Task Restore_AfterAConcurrentChange_ShowsTheConflict()
    {
        var (host, store, revisions) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;
        var current = await SeedAsync(store, Me);
        var oldest = (await revisions.ListAsync(Path, 1, 10, default)).Items[1];
        var cut = Edit(host);
        await cut.Find($"button[data-revision='{oldest.Id}']").ClickAsync();
        _ = await store.SaveAsync(current with { Body = "Other" }, current.Version, default);

        await cut.Find("#history-restore").ClickAsync();

        _ = await Assert.That(cut.Find("section [role=alert]").TextContent).Contains("changed in the meantime");
        _ = await Assert.That((await store.GetAsync(Path, default))!.Body).IsEqualTo("Other");
    }

    [Test]
    public async Task Restore_ByAnActorWithoutTheRight_IsRefused()
    {
        var (host, store, revisions) = NewHost(RoleHost.AuthorClaim);
        using var _h = host;
        _ = await SeedAsync(store, Me);
        var oldest = (await revisions.ListAsync(Path, 1, 10, default)).Items[1];
        var cut = Edit(host);
        await cut.Find($"button[data-revision='{oldest.Id}']").ClickAsync();
        // The item is published meanwhile: the author may not change it any more.
        var current = (await store.GetAsync(Path, default))!;
        _ = await store.SaveAsync(current with { Draft = false }, current.Version, default);

        await cut.Find("#history-restore").ClickAsync();

        _ = await Assert.That((await store.GetAsync(Path, default))!.Body).IsEqualTo("Second body");
        _ = await Assert
            .That(cut.Find("section [role=alert]").TextContent)
            .IsEqualTo("This action is not permitted for your role.");
    }
}
