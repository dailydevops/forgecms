namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Admin.Diagnostics;
using NetEvolve.Pulse.Extensibility;

/// <summary>What each role sees and can trigger on the admin pages. Every hidden action is refused again by the commands (see <see cref="RoleCommandTests"/>).</summary>
public class RolePageTests
{
    private const string Me = "author-1";
    private const string Other = "other-2";

    private sealed class CountingDiagnostics : IContentDiagnostics
    {
        public int Reads { get; private set; }

        public int DroppedCount => 0;

        public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null)
        {
            Reads++;
            return [new(ContentDiagnosticSeverity.Warning, "Code", "blog/a.md", 1, 1, "Synthetic message")];
        }
    }

    private static IRenderedComponent<ContentListPage> List(RoleHost host) =>
        host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, "blog"));

    private static IRenderedComponent<ContentEditPage> Edit(RoleHost host, string? path) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, path).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static async Task<RoleHost> Seeded(string role)
    {
        var host = new RoleHost(role, Me);
        _ = await host.SeedAsync("own", Me);
        _ = await host.SeedAsync("foreign", Other);
        _ = await host.SeedAsync("own-pub", Me, draft: false);
        _ = await host.SeedAsync("foreign-pub", Other, draft: false);
        return host;
    }

    [Test]
    public async Task List_Author_ShowsAllItemsAndNoPublishButton()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);

        var cut = List(host);

        var rows = cut.FindAll("tbody tr").Select(r => r.TextContent).ToArray();
        _ = await Assert.That(rows.Length).IsEqualTo(4);
        _ = await Assert.That(rows.Any(r => r.Contains("FOREIGN", StringComparison.Ordinal))).IsTrue();
        _ = await Assert.That(cut.FindAll("tbody button")).IsEmpty();
        _ = await Assert.That(cut.Markup).Contains("/new");
    }

    [Test]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.AdminClaim)]
    public async Task List_EditorAndAdmin_ShowAllItemsWithPublishButtons(string role)
    {
        using var host = await Seeded(role);

        var cut = List(host);

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(4);
        _ = await Assert.That(cut.FindAll("tbody button").Count).IsEqualTo(4);
    }

    [Test]
    public async Task List_NoMappedRole_ShowsNothingAndNoActions()
    {
        using var host = await Seeded(RoleHost.ViewerClaim);

        var cut = List(host);

        _ = await Assert.That(cut.FindAll("tbody tr")).IsEmpty();
        _ = await Assert.That(cut.Markup).DoesNotContain("/new");
    }

    [Test]
    public async Task List_PublishAfterRoleRemoved_IsRefusedAndShowsTheMessage()
    {
        using var host = await Seeded(RoleHost.EditorClaim);
        var cut = List(host);
        host.State.Replace(Me, null, raise: false);

        await cut.FindAll("tbody button").First(b => b.TextContent == "Publish").ClickAsync();

        _ = await Assert.That(cut.Find("p[role=status]").TextContent).Contains("not permitted");
        var drafts = (await host.Store.QueryAsync(new(ContentQueryCollection, 50, true, null, 1), default)).Items.Count(
            i => i.Draft
        );
        _ = await Assert.That(drafts).IsEqualTo(2);
    }

    private const string ContentQueryCollection = "blog";

    [Test]
    public async Task Edit_Author_UnknownItem_AnswersNotFound()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);

        var unknown = Edit(host, "blog/does-not-exist.md").Markup;

        _ = await Assert.That(unknown).Contains("Content item not found.");
    }

    [Test]
    [Arguments("blog/foreign.md")]
    [Arguments("blog/foreign-pub.md")]
    public async Task Edit_Author_ForeignItem_OpensReadOnlyWithoutAnyAction(string path)
    {
        using var host = await Seeded(RoleHost.AuthorClaim);

        var cut = Edit(host, path);

        _ = await Assert.That(cut.Markup).Contains("read-only");
        _ = await Assert.That(cut.Find("#title").HasAttribute("disabled")).IsTrue();
        _ = await Assert.That(cut.Find("#body").HasAttribute("disabled")).IsTrue();
        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent is "Save" or "Delete")).IsFalse();
        _ = await Assert.That(cut.FindAll("#draft")).IsEmpty();
        _ = await Assert.That(cut.FindAll("#permalink")).IsEmpty();
    }

    [Test]
    public async Task Edit_Author_ForeignItem_SubmittedByHand_ChangesNothing()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);
        var cut = Edit(host, "blog/foreign.md");
        var before = await host.Store.GetAsync(new("blog/foreign.md"), default);

        // A crafted submit of the form that has no save button.
        await cut.Find("form").SubmitAsync();

        var after = await host.Store.GetAsync(new("blog/foreign.md"), default);
        _ = await Assert.That(after!.Version).IsEqualTo(before!.Version);
        _ = await Assert.That(after.Title).IsEqualTo("FOREIGN");
    }

    [Test]
    public async Task Edit_Author_ForeignItemOpen_DirectCommandsAreStillRefused()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);
        var cut = Edit(host, "blog/foreign.md");
        var foreign = (await host.Store.GetAsync(new("blog/foreign.md"), default))!;
        using var scope = host.Context.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

        _ = await Assert.ThrowsAsync<PermissionDeniedException>(async () =>
            await mediator.SendAsync<SaveContent, ContentItem>(
                new SaveContent(foreign with { Title = "Changed" }, foreign.Version),
                default
            )
        );
        _ = await Assert.ThrowsAsync<PermissionDeniedException>(async () =>
            await mediator.SendAsync<SaveContent, ContentItem>(
                new SaveContent(foreign with { Draft = false }, foreign.Version),
                default
            )
        );
        _ = await Assert.ThrowsAsync<PermissionDeniedException>(async () =>
            await mediator.SendAsync(new DeleteContent(foreign.Path, foreign.Version!.Value), default)
        );

        var stored = await host.Store.GetAsync(foreign.Path, default);
        _ = await Assert.That(stored!.Title).IsEqualTo("FOREIGN");
        _ = await Assert.That(stored.Draft).IsTrue();
        _ = await Assert.That(cut.Markup).Contains("read-only");
    }

    [Test]
    public async Task Edit_Author_OwnDraft_HidesPublishPermalinkAndKeepsDelete()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);

        var cut = Edit(host, "blog/own.md");

        _ = await Assert.That(cut.FindAll("#draft")).IsEmpty();
        _ = await Assert.That(cut.FindAll("#permalink")).IsEmpty();
        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent == "Delete")).IsTrue();
        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent == "Save")).IsTrue();
    }

    [Test]
    public async Task Edit_Author_OwnPublishedItem_IsReadOnly()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);

        var cut = Edit(host, "blog/own-pub.md");

        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent is "Save" or "Delete")).IsFalse();
        _ = await Assert.That(cut.Find("#title").HasAttribute("disabled")).IsTrue();
        _ = await Assert.That(cut.Markup).Contains("read-only");
    }

    [Test]
    public async Task Edit_Author_DraftWithReservedKey_IsReadOnly()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, Me);
        _ = await host.SeedAsync("keyed", Me, metadata: new Dictionary<string, object?> { ["permalink"] = "/x" });

        var cut = Edit(host, "blog/keyed.md");

        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent == "Save")).IsFalse();
    }

    [Test]
    public async Task Edit_Author_NewItem_IsSavedAsDraftOwnedByTheAuthor()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, Me);
        var cut = Edit(host, null);
        await cut.Find("#title").InputAsync(new() { Value = "First" });
        await cut.Find("#slug").InputAsync(new() { Value = "first" });

        await cut.FindAll("button").Single(b => b.TextContent == "Save").ClickAsync();

        var saved = await host.Store.GetAsync(new("blog/first.md"), default);
        _ = await Assert.That(saved!.Draft).IsTrue();
        _ = await Assert.That(saved.OwnerId).IsEqualTo(Me);
    }

    [Test]
    public async Task Edit_Editor_ShowsPublishPermalinkAndDeleteForForeignItems()
    {
        using var host = await Seeded(RoleHost.EditorClaim);

        var cut = Edit(host, "blog/foreign.md");

        _ = await Assert.That(cut.FindAll("#draft").Count).IsEqualTo(1);
        _ = await Assert.That(cut.FindAll("#permalink").Count).IsEqualTo(1);
        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent == "Delete")).IsTrue();
    }

    [Test]
    public async Task Edit_NoMappedRole_IsDenied()
    {
        using var host = await Seeded(RoleHost.ViewerClaim);

        var existing = Edit(host, "blog/own.md");
        var created = Edit(host, null);

        _ = await Assert.That(existing.Markup).Contains("Content item not found.");
        _ = await Assert.That(created.Markup).Contains("not permitted");
        _ = await Assert.That(created.FindAll("form")).IsEmpty();
    }

    [Test]
    public async Task Edit_SaveAfterRoleRemoved_IsRefusedAndShowsTheMessage()
    {
        using var host = await Seeded(RoleHost.EditorClaim);
        var cut = Edit(host, "blog/foreign.md");
        await cut.Find("#title").InputAsync(new() { Value = "Changed" });
        host.State.Replace(Me, null, raise: false);

        await cut.FindAll("button").Single(b => b.TextContent == "Save").ClickAsync();

        _ = await Assert.That(cut.Markup).Contains("not permitted");
        _ = await Assert.That((await host.Store.GetAsync(new("blog/foreign.md"), default))!.Title).IsEqualTo("FOREIGN");
    }

    [Test]
    public async Task Diagnostics_Author_IsDeniedAndNeverReadsTheEntries()
    {
        using var host = await Seeded(RoleHost.AuthorClaim);
        var diagnostics = new CountingDiagnostics();
        _ = host.Context.Services.AddSingleton<IContentDiagnostics>(diagnostics);

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(diagnostics.Reads).IsEqualTo(0);
        _ = await Assert.That(cut.FindAll("table")).IsEmpty();
        _ = await Assert.That(cut.Markup).Contains("not permitted");
    }

    [Test]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.AdminClaim)]
    public async Task Diagnostics_EditorAndAdmin_SeeTheEntries(string role)
    {
        using var host = await Seeded(role);
        _ = host.Context.Services.AddSingleton<IContentDiagnostics>(new CountingDiagnostics());

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);
    }

    [Test]
    public async Task DiagnosticsNav_FollowsTheRoleOfTheCurrentState()
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, Me);

        var cut = host.Context.Render<DiagnosticsNav>();
        _ = await Assert.That(cut.FindAll("a")).IsEmpty();

        host.State.Replace(Me, RoleHost.EditorClaim, raise: true);
        await cut.WaitForAssertionAsync(() => _ = cut.Find("a"));
    }
}
