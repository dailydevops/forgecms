namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>State column and filter in the list, and the review and schedule actions in the editor, per role.</summary>
public class PublishingWorkflowTests
{
    private const string Me = "author-1";
    private const string Other = "other-2";
    private static readonly DateTimeOffset Now = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);

    private sealed class Config(bool review) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new(
                "Synthetic site",
                new Uri("https://example.test/"),
                [
                    new CollectionDefinition(
                        "blog",
                        "blog",
                        new UrlPattern("/blog/{slug}"),
                        new ContentSort(ContentSortField.Title, SortDirection.Ascending),
                        "PageLayout",
                        ListingPlaces.Header
                    ),
                ],
                null,
                "en",
                [],
                MissingTranslationMode.Fallback,
                review
            );
    }

    private static RoleHost Host(string role, bool review = true)
    {
        var host = new RoleHost(role, Me);
        _ = host
            .Context.Services.AddSingleton<ISiteConfigurationProvider>(new Config(review))
            .AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        return host;
    }

    private static Dictionary<string, object?> Review => new() { ["status"] = "review" };

    private static IRenderedComponent<ContentListPage> List(RoleHost host) =>
        host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, "blog"));

    private static IRenderedComponent<ContentEditPage> Edit(RoleHost host, string slug) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog")
                .Add(c => c.Path, $"blog/{slug}.md")
                .Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static string[] Buttons(IRenderedComponent<ContentEditPage> cut) =>
        [.. cut.FindAll("button").Select(b => b.TextContent.Trim())];

    private static Task Click(IRenderedComponent<ContentEditPage> cut, string id) => cut.Find($"#{id}").ClickAsync();

    private static async Task<ContentItem> Stored(RoleHost host, string slug) =>
        (await host.Store.GetAsync(new ContentPath($"blog/{slug}.md"), default))!;

    // ---- list ----

    [Test]
    public async Task List_ShowsTheFourStates_ScheduledWithUtcTime()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("d", Me);
        _ = await host.SeedAsync("r", Me, metadata: Review);
        _ = await host.SeedAsync(
            "s",
            Me,
            draft: false,
            metadata: new Dictionary<string, object?> { ["publishAt"] = "2031-06-01T09:30:00Z" }
        );
        _ = await host.SeedAsync("p", Me, draft: false);

        var cut = List(host);

        var rows = cut.FindAll("tbody tr").ToDictionary(r => r.QuerySelector("a")!.TextContent, r => r.TextContent);
        _ = await Assert.That(rows["D"]).Contains("Draft");
        _ = await Assert.That(rows["R"]).Contains("In review");
        _ = await Assert.That(rows["S"]).Contains("Scheduled for 2031-06-01 09:30:00 UTC");
        _ = await Assert.That(rows["P"]).Contains("Published");
    }

    [Test]
    public async Task List_PastOrInvalidPublishAt_IsPublishedOrDraft()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync(
            "past",
            Me,
            draft: false,
            metadata: new Dictionary<string, object?> { ["publishAt"] = "2031-01-01" }
        );
        _ = await host.SeedAsync(
            "bad",
            Me,
            draft: false,
            metadata: new Dictionary<string, object?> { ["publishAt"] = "soon" }
        );

        var cut = List(host);

        var rows = cut.FindAll("tbody tr").ToDictionary(r => r.QuerySelector("a")!.TextContent, r => r.TextContent);
        _ = await Assert.That(rows["PAST"]).Contains("Published");
        _ = await Assert.That(rows["BAD"]).Contains("Draft");
    }

    [Test]
    public async Task List_StateFilter_ShowsOnlyTheChosenState()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("d", Me);
        _ = await host.SeedAsync("r", Me, metadata: Review);
        _ = await host.SeedAsync("p", Me, draft: false);
        var cut = List(host);

        await cut.Find("#state-filter").ChangeAsync(new ChangeEventArgs { Value = "InReview" });

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);
        _ = await Assert.That(cut.Find("tbody tr").TextContent).Contains("In review");
        await cut.Find("#state-filter").ChangeAsync(new ChangeEventArgs { Value = "all" });
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(3);
    }

    [Test]
    public async Task List_ItemInReview_HasNoPublishToggle()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("r", Me, metadata: Review);

        var cut = List(host);

        _ = await Assert.That(cut.FindAll("tbody button")).IsEmpty();
    }

    // ---- editor: author ----

    [Test]
    public async Task Author_SubmitsOwnDraft_ThenWithdraws()
    {
        using var host = Host(RoleHost.AuthorClaim);
        _ = await host.SeedAsync("own", Me);
        var cut = Edit(host, "own");
        _ = await Assert.That(Buttons(cut)).Contains("Submit for review");
        _ = await Assert.That(Buttons(cut)).DoesNotContain("Withdraw from review");

        await Click(cut, "submit");

        _ = await Assert.That((await Stored(host, "own")).Metadata["status"]).IsEqualTo("review");
        _ = await Assert.That(cut.Find("#state").TextContent).Contains("In review");
        _ = await Assert.That(Buttons(cut)).Contains("Withdraw from review");
        _ = await Assert.That(Buttons(cut)).DoesNotContain("Save");
        _ = await Assert.That(cut.Find("#title").HasAttribute("disabled")).IsTrue();

        await Click(cut, "withdraw");

        _ = await Assert.That((await Stored(host, "own")).Metadata.ContainsKey("status")).IsFalse();
        _ = await Assert.That(Buttons(cut)).Contains("Submit for review");
    }

    [Test]
    public async Task Author_ReviewOff_OffersNeitherSubmitNorWithdraw()
    {
        using var host = Host(RoleHost.AuthorClaim, review: false);
        _ = await host.SeedAsync("own", Me);
        _ = await host.SeedAsync("rev", Me, metadata: Review);

        _ = await Assert.That(Buttons(Edit(host, "own"))).DoesNotContain("Submit for review");
        _ = await Assert.That(Buttons(Edit(host, "rev"))).DoesNotContain("Withdraw from review");
    }

    [Test]
    public async Task Author_ForeignItem_ReadOnlyWithoutActions()
    {
        using var host = Host(RoleHost.AuthorClaim);
        _ = await host.SeedAsync("foreign", Other);
        _ = await host.SeedAsync("foreign-rev", Other, metadata: Review);

        foreach (var slug in new[] { "foreign", "foreign-rev" })
        {
            var buttons = Buttons(Edit(host, slug));
            _ = await Assert.That(buttons.Any(b => b is "Submit for review" or "Withdraw from review")).IsFalse();
            _ = await Assert.That(buttons.Any(b => b is "Approve" or "Reject" or "Schedule")).IsFalse();
        }
    }

    [Test]
    public async Task Author_NeverSeesApproveRejectOrScheduleField()
    {
        using var host = Host(RoleHost.AuthorClaim);
        _ = await host.SeedAsync("rev", Me, metadata: Review);

        var cut = Edit(host, "rev");

        _ = await Assert.That(cut.FindAll("#publish-at")).IsEmpty();
        _ = await Assert.That(Buttons(cut).Any(b => b is "Approve" or "Reject")).IsFalse();
    }

    // ---- editor: editor ----

    [Test]
    public async Task Editor_Approve_PublishesAtOnce()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");

        await Click(cut, "approve");

        var item = await Stored(host, "rev");
        _ = await Assert.That(item.Draft).IsFalse();
        _ = await Assert.That(item.Metadata.ContainsKey("status")).IsFalse();
        _ = await Assert.That(cut.Find("#state").TextContent).Contains("Published");
    }

    [Test]
    public async Task Editor_ApproveWithTime_Schedules()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");
        await cut.Find("#publish-at").ChangeAsync(new ChangeEventArgs { Value = "2031-06-01T09:30" });

        await Click(cut, "approve");

        var item = await Stored(host, "rev");
        _ = await Assert.That(item.Draft).IsFalse();
        _ = await Assert.That(item.Metadata["publishAt"]).IsEqualTo("2031-06-01T09:30:00Z");
        _ = await Assert.That(cut.Find("#state").TextContent).Contains("Scheduled for 2031-06-01 09:30:00 UTC");
    }

    [Test]
    public async Task Editor_ApproveWithPastTime_IsRefusedWithMessage()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");
        await cut.Find("#publish-at").ChangeAsync(new ChangeEventArgs { Value = "2031-05-06T07:00" });

        await Click(cut, "approve");

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("must be in the future");
        _ = await Assert.That((await Stored(host, "rev")).Draft).IsTrue();
    }

    [Test]
    public async Task Editor_Reject_BackToDraft()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");

        await Click(cut, "reject");

        var item = await Stored(host, "rev");
        _ = await Assert.That(item.Draft).IsTrue();
        _ = await Assert.That(item.Metadata.ContainsKey("status")).IsFalse();
        _ = await Assert.That(cut.Find("#state").TextContent).Contains("Draft");
    }

    [Test]
    public async Task Editor_ReviewOff_StillFinishesItemsInReview_ButNoSubmit()
    {
        using var host = Host(RoleHost.EditorClaim, review: false);
        _ = await host.SeedAsync("rev", Me, metadata: Review);
        _ = await host.SeedAsync("own", Me);

        var buttons = Buttons(Edit(host, "rev"));
        _ = await Assert.That(buttons).Contains("Approve");
        _ = await Assert.That(buttons).Contains("Reject");
        _ = await Assert.That(Buttons(Edit(host, "own"))).DoesNotContain("Submit for review");
    }

    [Test]
    public async Task Editor_Schedule_SetsDraftFalseAndPublishAt()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("d", Other);
        var cut = Edit(host, "d");
        _ = await Assert.That(cut.Find("label[for=publish-at]").TextContent).Contains("UTC");
        await cut.Find("#publish-at").ChangeAsync(new ChangeEventArgs { Value = "2031-06-01T09:30" });

        await Click(cut, "schedule");

        var item = await Stored(host, "d");
        _ = await Assert.That(item.Draft).IsFalse();
        _ = await Assert.That(item.Metadata["publishAt"]).IsEqualTo("2031-06-01T09:30:00Z");
        _ = await Assert.That(cut.Find("#state").TextContent).Contains("Scheduled");
    }

    [Test]
    public async Task Editor_ScheduleWithoutOrPastTime_IsRefused()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("d", Other);
        var cut = Edit(host, "d");

        await Click(cut, "schedule");
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("Enter a time");

        await cut.Find("#publish-at").ChangeAsync(new ChangeEventArgs { Value = "2031-05-06T07:00" });
        await Click(cut, "schedule");
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("must be in the future");
        _ = await Assert.That((await Stored(host, "d")).Draft).IsTrue();
    }

    [Test]
    public async Task Editor_UnsavedEdits_BlockReviewAction()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");
        await cut.Find("#title").InputAsync(new ChangeEventArgs { Value = "Changed" });

        await Click(cut, "approve");

        _ = await Assert.That(cut.Markup).Contains("Save your changes first");
        _ = await Assert.That((await Stored(host, "rev")).Draft).IsTrue();
    }

    // ---- re-check and error mapping ----

    [Test]
    public async Task RightsLostAfterRender_ActionIsNotSent()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");
        host.State.Replace(Me, RoleHost.AuthorClaim, raise: false);

        await Click(cut, "approve");

        _ = await Assert.That(cut.Markup).Contains("not permitted for your role");
        _ = await Assert.That((await Stored(host, "rev")).Draft).IsTrue();
        _ = await Assert.That(cut.FindAll("#approve")).IsEmpty();
    }

    [Test]
    public async Task ItemChangedByAnother_ShowsConflictDialog()
    {
        using var host = Host(RoleHost.EditorClaim);
        var seeded = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");
        _ = await host.Store.SaveAsync(seeded with { Title = "Other edit" }, seeded.Version, default);

        await Click(cut, "approve");

        _ = await Assert.That(cut.FindAll("#conflict-title").Count).IsEqualTo(1);
        _ = await Assert.That((await Stored(host, "rev")).Draft).IsTrue();
    }

    // Answers the stored item as published once flipped, with the same version: the state the handler sees differs from the page's.
    private sealed class FlippingStore(IContentStore inner) : IContentStore
    {
        public bool Flip { get; set; }

        public async ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var item = await inner.GetAsync(path, ct);
            return Flip && item is not null
                ? item with
                {
                    Draft = false,
                    Metadata = new Dictionary<string, object?>(),
                }
                : item;
        }

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            inner.QueryAsync(query, ct);

        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) => inner.SaveAsync(item, expectedVersion, ct);

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            inner.DeleteAsync(path, expectedVersion, ct);
    }

    [Test]
    public async Task ItemNoLongerInReview_ShowsInvalidTransitionMessage()
    {
        using var host = Host(RoleHost.EditorClaim);
        _ = await host.SeedAsync("rev", Other, metadata: Review);
        var flipping = new FlippingStore(host.Store);
        _ = host.Context.Services.AddSingleton<IContentStore>(flipping);
        var cut = Edit(host, "rev");
        flipping.Flip = true;

        await Click(cut, "approve");

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("no longer in the state");
        _ = await Assert.That(cut.Markup).DoesNotContain("Exception");
    }

    [Test]
    public async Task ItemDeleted_NavigatesToListWithGoneStatus()
    {
        using var host = Host(RoleHost.EditorClaim);
        var seeded = await host.SeedAsync("rev", Other, metadata: Review);
        var cut = Edit(host, "rev");
        await host.Store.DeleteAsync(seeded.Path, seeded.Version!.Value, default);

        await Click(cut, "reject");

        var nav = host.Context.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        _ = await Assert.That(nav.Uri).Contains("status=gone");
    }
}
