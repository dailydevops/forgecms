namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;

public class ContentEditPageTests
{
    private static ChangeEventArgs Value(object value) => new() { Value = value };

    private static IRenderedComponent<ContentEditPage> RenderNew(ContentTestHost host, string collection = "blog") =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, collection).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static IRenderedComponent<ContentEditPage> RenderEdit(
        ContentTestHost host,
        string path = "blog/a.md",
        string collection = "blog"
    ) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, collection).Add(c => c.Path, path).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static IElement ButtonByText(IRenderedComponent<ContentEditPage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent == text);

    private static NavigationManager Nav(ContentTestHost host) =>
        host.Context.Services.GetRequiredService<NavigationManager>();

    // --- not found ---------------------------------------------------------------------------------------------

    [Test]
    public async Task Render_UnknownCollection_ShowsNotFound()
    {
        using var host = new ContentTestHost();

        var cut = RenderNew(host, "nope");

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("Collection not found.");
    }

    [Test]
    [Arguments("blog/missing.md")]
    [Arguments("../escape.md")]
    public async Task Render_UnknownOrInvalidPath_ShowsNotFound(string path)
    {
        using var host = new ContentTestHost();

        var cut = RenderEdit(host, path);

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("Content item not found.");
    }

    // --- create ------------------------------------------------------------------------------------------------

    [Test]
    public async Task New_ProposesSlugFromTitle_UntilAuthorEditsIt()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);

        await cut.Find("#title").InputAsync(Value("Hello Wörld, again!"));
        _ = await Assert.That(cut.Find("#slug").GetAttribute("value")).IsEqualTo("hello-world-again");

        await cut.Find("#slug").InputAsync(Value("custom"));
        await cut.Find("#title").InputAsync(Value("Something else"));
        _ = await Assert.That(cut.Find("#slug").GetAttribute("value")).IsEqualTo("custom");
    }

    [Test]
    public async Task New_Save_CreatesItemThroughCommand_AndOpensEditor()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);
        await cut.Find("#title").InputAsync(Value("  First post "));
        await cut.Find("#date").ChangeAsync(Value("2026-03-04T10:15"));
        await cut.Find("#draft").ChangeAsync(Value(true));
        await cut.Find("#permalink").InputAsync(Value("/first"));
        await cut.Find("#body").InputAsync(Value("Hello"));

        await cut.Find("form").SubmitAsync();

        var stored = await host.Store.GetAsync(new ContentPath("blog/first-post.md"), default);
        _ = await Assert.That(stored).IsNotNull();
        _ = await Assert.That(stored!.Title).IsEqualTo("First post");
        _ = await Assert.That(stored.Collection).IsEqualTo("blog");
        _ = await Assert.That(stored.Id).IsNotEqualTo(ContentId.Empty);
        _ = await Assert.That(stored.Draft).IsTrue();
        _ = await Assert.That(stored.Body).IsEqualTo("Hello");
        _ = await Assert.That(stored.Metadata["permalink"]).IsEqualTo("/first");
        _ = await Assert.That(stored.Date).IsEqualTo(new DateTimeOffset(2026, 3, 4, 10, 15, 0, TimeSpan.Zero));
        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/content/blog/edit/blog/first-post.md");
    }

    [Test]
    public async Task New_EmptyTitle_ShowsError()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("The title is required.");
    }

    [Test]
    [Arguments("Has Space")]
    [Arguments("under_score")]
    [Arguments("")]
    [Arguments("double--hyphen")]
    public async Task New_InvalidSlug_ShowsErrorAndStoresNothing(string slug)
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);
        var slugRef = cut.Find("#slug").GetAttribute("blazor:elementReference");
        await cut.Find("#title").InputAsync(Value("Title"));
        await cut.Find("#slug").InputAsync(Value(slug));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("lowercase letters");
        _ = await Assert
            .That((await host.Store.QueryAsync(new ContentQuery("blog", 10, true), default)).TotalCount)
            .IsEqualTo(0);
    }

    [Test]
    public async Task New_ExistingPath_IsAnErrorAndNeverOverwrites()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("taken", "Original");
        var cut = RenderNew(host);
        await cut.Find("#title").InputAsync(Value("Taken"));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("An item with this path already exists.");
        var stored = await host.Store.GetAsync(new ContentPath("blog/taken.md"), default);
        _ = await Assert.That(stored!.Title).IsEqualTo("Original");
    }

    [Test]
    public async Task New_PathAppearsDuringSave_IsReportedAsExisting()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("taken", "Original");
        var racing = new RacingContentStore(host.Store) { OnGet = _ => null };
        _ = host.Context.Services.AddSingleton<IContentStore>(racing);
        var cut = RenderNew(host);
        await cut.Find("#title").InputAsync(Value("Taken"));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("An item with this path already exists.");
    }

    [Test]
    public async Task New_InvalidDateText_MeansNoDate()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);
        await cut.Find("#title").InputAsync(Value("Dateless"));
        await cut.Find("#date").ChangeAsync(Value("2026-03-04T10:15"));
        await cut.Find("#date").ChangeAsync(Value("not a date"));

        await cut.Find("form").SubmitAsync();

        var stored = await host.Store.GetAsync(new ContentPath("blog/dateless.md"), default);
        _ = await Assert.That(stored!.Date).IsNull();
    }

    // --- edit and save -----------------------------------------------------------------------------------------

    [Test]
    public async Task Edit_ShowsStoredValuesWithLabelledInputs()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync(
            "a",
            "Alpha",
            draft: true,
            body: "Text",
            metadata: new Dictionary<string, object?> { ["permalink"] = "/alpha" }
        );

        var cut = RenderEdit(host);

        _ = await Assert.That(cut.Find("#title").GetAttribute("value")).IsEqualTo("Alpha");
        _ = await Assert.That(cut.Find("#draft").HasAttribute("checked")).IsTrue();
        _ = await Assert.That(cut.Find("#permalink").GetAttribute("value")).IsEqualTo("/alpha");
        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo("Text");
        foreach (var id in new[] { "title", "date", "draft", "permalink", "body" })
        {
            _ = await Assert.That(cut.Find($"label[for={id}]")).IsNotNull();
        }

        _ = await Assert.That(cut.Markup).Contains("blog/a.md");
        _ = await Assert.That(cut.FindAll("#slug").Count).IsEqualTo(0);
    }

    [Test]
    public async Task Save_UpdatesItem_PreservesOrderAndOtherMetadata_AndKeepsDateWithSeconds()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync(
            "a",
            "Alpha",
            metadata: new Dictionary<string, object?> { ["tags"] = "x", ["permalink"] = "/old" }
        );
        var withDate = await host.Store.SaveAsync(
            seeded with
            {
                Date = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            },
            seeded.Version,
            default
        );
        var cut = RenderEdit(host);
        await cut.Find("#title").InputAsync(Value("Alpha 2"));
        await cut.Find("#permalink").InputAsync(Value("  "));

        await cut.Find("form").SubmitAsync();

        var stored = await host.Store.GetAsync(withDate.Path, default);
        _ = await Assert.That(stored!.Title).IsEqualTo("Alpha 2");
        _ = await Assert.That(stored.Order).IsEqualTo(7);
        _ = await Assert.That(stored.Metadata["tags"]).IsEqualTo("x");
        _ = await Assert.That(stored.Metadata.ContainsKey("permalink")).IsFalse();
        _ = await Assert.That(stored.Date).IsEqualTo(withDate.Date);
        _ = await Assert.That(stored.Id).IsEqualTo(withDate.Id);
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("Saved.");
    }

    [Test]
    public async Task Save_DateChangedAndRemoved()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);

        await cut.Find("#date").ChangeAsync(Value("2027-05-06T07:08"));
        await cut.Find("form").SubmitAsync();
        var stored = await host.Store.GetAsync(new ContentPath("blog/a.md"), default);
        _ = await Assert.That(stored!.Date).IsEqualTo(new DateTimeOffset(2027, 5, 6, 7, 8, 0, TimeSpan.Zero));

        await cut.Find("#date").ChangeAsync(Value(string.Empty));
        await cut.Find("form").SubmitAsync();
        stored = await host.Store.GetAsync(new ContentPath("blog/a.md"), default);
        _ = await Assert.That(stored!.Date).IsNull();
    }

    [Test]
    public async Task Save_DraftSwitch_IsStored()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);

        await cut.Find("#draft").ChangeAsync(Value(true));
        await cut.Find("form").SubmitAsync();

        var stored = await host.Store.GetAsync(new ContentPath("blog/a.md"), default);
        _ = await Assert.That(stored!.Draft).IsTrue();
    }

    [Test]
    public async Task Save_Twice_UsesTheNewVersion()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);

        await cut.Find("#title").InputAsync(Value("One"));
        await cut.Find("form").SubmitAsync();
        await cut.Find("#title").InputAsync(Value("Two"));
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        var stored = await host.Store.GetAsync(new ContentPath("blog/a.md"), default);
        _ = await Assert.That(stored!.Title).IsEqualTo("Two");
    }

    [Test]
    public async Task ParametersChange_ReloadsOtherItem()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        _ = await host.SeedAsync("b", "Bravo");
        var cut = RenderEdit(host);

        cut.Render(p => p.Add(c => c.Path, "blog/b.md"));
        _ = await Assert.That(cut.Find("#title").GetAttribute("value")).IsEqualTo("Bravo");

        cut.Render(p => p.Add(c => c.Path, "blog/b.md"));
        _ = await Assert.That(cut.Find("#title").GetAttribute("value")).IsEqualTo("Bravo");
    }

    // --- conflict ----------------------------------------------------------------------------------------------

    private static async Task<(IRenderedComponent<ContentEditPage> Cut, ContentItem Seeded)> StaleAsync(
        ContentTestHost host
    )
    {
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        _ = await host.Store.SaveAsync(
            seeded with
            {
                Title = "Theirs",
                Version = seeded.Version,
            },
            seeded.Version,
            default
        );
        await cut.Find("#title").InputAsync(Value("Mine"));
        await cut.Find("form").SubmitAsync();
        return (cut, seeded);
    }

    [Test]
    public async Task Conflict_ShowsDialog_AndReloadTakesTheStoredVersion()
    {
        using var host = new ContentTestHost();
        var (cut, _) = await StaleAsync(host);

        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("Version conflict");
        await ButtonByText(cut, "Reload").ClickAsync();

        _ = await Assert.That(cut.Find("#title").GetAttribute("value")).IsEqualTo("Theirs");
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
    }

    [Test]
    public async Task Conflict_OverwriteAfterConfirmation_SavesMine()
    {
        using var host = new ContentTestHost();
        var (cut, seeded) = await StaleAsync(host);

        await ButtonByText(cut, "Overwrite").ClickAsync();
        await ButtonByText(cut, "Yes, overwrite").ClickAsync();

        var stored = await host.Store.GetAsync(seeded.Path, default);
        _ = await Assert.That(stored!.Title).IsEqualTo("Mine");
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        _ = await Assert.That(cut.Find("[role=status]").TextContent).IsEqualTo("Saved.");
    }

    [Test]
    public async Task Conflict_ReloadWhenDeletedMeanwhile_GoesBackToList()
    {
        using var host = new ContentTestHost();
        var (cut, seeded) = await StaleAsync(host);
        var current = await host.Store.GetAsync(seeded.Path, default);
        await host.Store.DeleteAsync(seeded.Path, current!.Version!.Value, default);

        await ButtonByText(cut, "Reload").ClickAsync();

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/content/blog?status=gone");
    }

    [Test]
    public async Task Conflict_OverwriteWhenDeletedMeanwhile_GoesBackToList()
    {
        using var host = new ContentTestHost();
        var (cut, seeded) = await StaleAsync(host);
        var current = await host.Store.GetAsync(seeded.Path, default);
        await host.Store.DeleteAsync(seeded.Path, current!.Version!.Value, default);

        await ButtonByText(cut, "Overwrite").ClickAsync();
        await ButtonByText(cut, "Yes, overwrite").ClickAsync();

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/content/blog?status=gone");
    }

    [Test]
    public async Task Conflict_ChangedAgainWhileDialogOpen_StaysInDialog()
    {
        using var host = new ContentTestHost();
        var racing = new RacingContentStore(host.Store);
        _ = host.Context.Services.AddSingleton<IContentStore>(racing);
        var (cut, _) = await StaleAsync(host);
        // A third writer saves right after the dialog read the stored version.
        racing.OnGet = item => item! with { Version = new ContentVersion("stale") };

        await ButtonByText(cut, "Overwrite").ClickAsync();
        await ButtonByText(cut, "Yes, overwrite").ClickAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(1);
    }

    [Test]
    public async Task Save_WhenDeletedMeanwhile_GoesBackToList()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        await host.Store.DeleteAsync(seeded.Path, seeded.Version!.Value, default);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/content/blog?status=gone");
    }

    // --- delete ------------------------------------------------------------------------------------------------

    [Test]
    public async Task Delete_NeedsConfirmation_Cancel_Keeps()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);

        await ButtonByText(cut, "Delete").ClickAsync();
        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("Delete this item permanently?");
        await ButtonByText(cut, "Cancel").ClickAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        _ = await Assert.That(await host.Store.GetAsync(seeded.Path, default)).IsNotNull();
    }

    [Test]
    public async Task Delete_Confirmed_DeletesAndReturnsToList()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);

        await ButtonByText(cut, "Delete").ClickAsync();
        await ButtonByText(cut, "Delete now").ClickAsync();

        _ = await Assert.That(await host.Store.GetAsync(seeded.Path, default)).IsNull();
        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/content/blog?status=deleted");
    }

    [Test]
    public async Task Delete_StaleVersion_ShowsDialogWithoutOverwrite()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        _ = await host.Store.SaveAsync(
            seeded with
            {
                Title = "Theirs",
                Version = seeded.Version,
            },
            seeded.Version,
            default
        );

        await ButtonByText(cut, "Delete").ClickAsync();
        await ButtonByText(cut, "Delete now").ClickAsync();

        _ = await Assert
            .That(cut.FindAll("[role=alertdialog] button").Select(b => b.TextContent))
            .IsEquivalentTo(["Reload"]);
        _ = await Assert.That(await host.Store.GetAsync(seeded.Path, default)).IsNotNull();
    }

    [Test]
    public async Task Delete_WhenGoneMeanwhile_GoesBackToList()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        await host.Store.DeleteAsync(seeded.Path, seeded.Version!.Value, default);

        await ButtonByText(cut, "Delete").ClickAsync();
        await ButtonByText(cut, "Delete now").ClickAsync();

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/content/blog?status=gone");
    }

    // --- preview -----------------------------------------------------------------------------------------------

    [Test]
    public async Task Preview_IsSandboxedIframe_WithoutScriptOrSameOrigin()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "<p>hi</p>");

        var cut = RenderEdit(host);

        var frame = cut.Find("iframe");
        _ = await Assert.That(frame.HasAttribute("sandbox")).IsTrue();
        _ = await Assert.That(frame.GetAttribute("sandbox")).IsEqualTo(string.Empty);
        _ = await Assert.That(frame.GetAttribute("srcdoc")).IsEqualTo("<p>hi</p>");
        _ = await Assert.That(cut.Markup).DoesNotContain("allow-scripts").And.DoesNotContain("allow-same-origin");
    }

    [Test]
    public async Task Preview_ScriptAndHandlers_AreOnlyAttributeEncodedInSrcdoc()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        const string Evil = "<script>alert(1)</script><img src=x onerror=\"alert(2)\">";

        await cut.Find("#body").InputAsync(Value(Evil));

        await cut.WaitForStateAsync(() => cut.Find("iframe").GetAttribute("srcdoc") == Evil);
        _ = await Assert.That(cut.Find("iframe").GetAttribute("srcdoc")).IsEqualTo(Evil);
        _ = await Assert.That(cut.FindAll("script").Count).IsEqualTo(0);
        _ = await Assert.That(cut.FindAll("img").Count).IsEqualTo(0);
        _ = await Assert.That(cut.FindAll("[onerror]").Count).IsEqualTo(0);
    }

    [Test]
    public async Task Preview_IsDebounced()
    {
        using var host = new ContentTestHost();
        var time = new FakeTimeProvider();
        _ = host.Context.Services.AddSingleton<TimeProvider>(time);
        _ = await host.SeedAsync("a", "Alpha", body: "old");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog")
                .Add(c => c.Path, "blog/a.md")
                .Add(c => c.PreviewDebounce, TimeSpan.FromMilliseconds(150))
        );

        await cut.Find("#body").InputAsync(Value("first"));
        time.Advance(TimeSpan.FromMilliseconds(100));
        await cut.Find("#body").InputAsync(Value("second"));
        // 200 ms after the first change, 100 ms after the last: the first timer was superseded, the second is not due.
        time.Advance(TimeSpan.FromMilliseconds(100));
        _ = await Assert.That(cut.Find("iframe").GetAttribute("srcdoc")).IsEqualTo("old");

        time.Advance(TimeSpan.FromMilliseconds(50));

        await cut.WaitForStateAsync(
            () => cut.Find("iframe").GetAttribute("srcdoc") == "second",
            TimeSpan.FromSeconds(5)
        );
    }

    // --- unsaved changes ---------------------------------------------------------------------------------------

    [Test]
    public async Task Navigation_WhenClean_IsNotBlocked()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        _ = RenderEdit(host);

        Nav(host).NavigateTo("/elsewhere");

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/elsewhere");
    }

    [Test]
    public async Task Navigation_WhenDirty_AsksAndCanStay()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        await cut.Find("#title").InputAsync(Value("Changed"));

        Nav(host).NavigateTo("/elsewhere");

        _ = await Assert.That(Nav(host).Uri).DoesNotContain("elsewhere");
        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("unsaved changes");
        await ButtonByText(cut, "Stay").ClickAsync();
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        _ = await Assert.That(cut.Find("#title").GetAttribute("value")).IsEqualTo("Changed");
    }

    [Test]
    public async Task Navigation_WhenDirty_DiscardLeaves()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        await cut.Find("#title").InputAsync(Value("Changed"));
        Nav(host).NavigateTo("/elsewhere");

        await ButtonByText(cut, "Discard changes").ClickAsync();

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/elsewhere");
    }

    [Test]
    public async Task Navigation_AfterSave_IsNotBlocked()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        await cut.Find("#title").InputAsync(Value("Changed"));
        await cut.Find("form").SubmitAsync();

        Nav(host).NavigateTo("/elsewhere");

        _ = await Assert.That(Nav(host).Uri).IsEqualTo("http://localhost/elsewhere");
    }

    // --- accessibility of errors and requirements (WCAG 3.3.1, 3.3.2) -----------------------------------------

    private static string? LastFocusedId(ContentTestHost host) =>
        host
            .Context.JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((ElementReference)i.Arguments[0]!).Id)
            .LastOrDefault();

    [Test]
    public async Task New_EmptyTitle_TiesErrorToTitleAndFocusesIt()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);
        var titleRef = cut.Find("#title").GetAttribute("blazor:elementReference");

        await cut.Find("form").SubmitAsync();

        var title = cut.Find("#title");
        _ = await Assert.That(title.GetAttribute("aria-invalid")).IsEqualTo("true");
        var describedBy = title.GetAttribute("aria-describedby")!;
        _ = await Assert.That(cut.Find("#" + describedBy).TextContent).IsEqualTo("The title is required.");
        _ = await Assert.That(cut.Find("#slug").GetAttribute("aria-invalid")).IsNull();
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).IsEqualTo("The title is required.");
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(titleRef);
    }

    [Test]
    [Arguments("Has Space")]
    [Arguments("")]
    public async Task New_InvalidSlug_TiesErrorToSlugAndFocusesIt(string slug)
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);
        var slugRef = cut.Find("#slug").GetAttribute("blazor:elementReference");
        await cut.Find("#title").InputAsync(Value("Title"));
        await cut.Find("#slug").InputAsync(Value(slug));

        await cut.Find("form").SubmitAsync();

        var input = cut.Find("#slug");
        _ = await Assert.That(input.GetAttribute("aria-invalid")).IsEqualTo("true");
        var ids = input.GetAttribute("aria-describedby")!.Split(' ');
        _ = await Assert.That(ids).Contains("slug-hint");
        var error = ids.Single(id => id != "slug-hint");
        _ = await Assert.That(cut.Find("#" + error).TextContent).Contains("lowercase letters");
        _ = await Assert.That(cut.Find("#title").GetAttribute("aria-invalid")).IsNull();
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(slugRef);
    }

    [Test]
    public async Task New_ExistingPath_TiesErrorToSlug()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("taken", "Original");
        var cut = RenderNew(host);
        await cut.Find("#title").InputAsync(Value("Taken"));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("#slug").GetAttribute("aria-invalid")).IsEqualTo("true");
        _ = await Assert.That(cut.Find("#slug-error").TextContent).IsEqualTo("An item with this path already exists.");
    }

    [Test]
    public async Task New_ValidInput_ClearsErrorMarkers()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);
        await cut.Find("form").SubmitAsync();
        await cut.Find("#title").InputAsync(Value("Fine"));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.FindAll("[aria-invalid]")).IsEmpty();
        _ = await Assert.That(cut.FindAll("#title-error")).IsEmpty();
    }

    [Test]
    public async Task Edit_EmptyTitle_TiesErrorToTitle()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "A");
        var cut = RenderEdit(host);
        await cut.Find("#title").InputAsync(Value(" "));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("#title").GetAttribute("aria-describedby")).IsEqualTo("title-error");
        _ = await Assert.That(cut.FindAll("#slug")).IsEmpty();
    }

    [Test]
    public async Task Form_MarksRequiredFields_AndDescribesSlugAndPermalinkFormat()
    {
        using var host = new ContentTestHost();
        var cut = RenderNew(host);

        foreach (var id in new[] { "title", "slug" })
        {
            var input = cut.Find("#" + id);
            _ = await Assert.That(input.HasAttribute("required")).IsTrue();
            _ = await Assert.That(input.GetAttribute("aria-required")).IsEqualTo("true");
            _ = await Assert.That(cut.Find($"label[for={id}]").TextContent).Contains("(required)");
        }

        _ = await Assert.That(cut.Find("#required-note").TextContent).Contains("(required)");
        _ = await Assert.That(cut.Find("#slug-hint").TextContent).Contains("single hyphens");
        _ = await Assert.That(cut.Find("#slug").GetAttribute("aria-describedby")).IsEqualTo("slug-hint");
        _ = await Assert.That(cut.Find("#permalink-hint").TextContent).Contains("starts with a slash");
        _ = await Assert.That(cut.Find("#permalink").GetAttribute("aria-describedby")).IsEqualTo("permalink-hint");
        _ = await Assert.That(cut.Find("#permalink").HasAttribute("required")).IsFalse();
        _ = await Assert.That(cut.Find("form").HasAttribute("novalidate")).IsTrue();
    }
}
