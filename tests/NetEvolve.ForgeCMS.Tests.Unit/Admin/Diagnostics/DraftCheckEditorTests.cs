namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Diagnostics;

using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

public class DraftCheckEditorTests
{
    private sealed class FakeDraftCheck : IContentDraftCheck
    {
        public List<(ContentPath Path, string Markdown, string? Permalink)> Calls { get; } = [];

        public Func<IReadOnlyList<ContentDiagnosticEntry>> Result { get; set; } = () => [];

        public ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckAsync(
            ContentPath path,
            string markdown,
            string? permalink,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            Calls.Add((path, markdown, permalink));
            return ValueTask.FromResult(Result());
        }

        public ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckPublishAtAsync(
            ContentPath path,
            string? publishAt,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<IReadOnlyList<ContentDiagnosticEntry>>([]);
    }

    private static ChangeEventArgs Value(object value) => new() { Value = value };

    private static ContentDiagnosticEntry Entry(
        ContentDiagnosticSeverity severity,
        string message = "Synthetic problem",
        string code = "SyntheticCode"
    ) => new(severity, code, "blog/first.md", 2, 5, message);

    private static ContentDiagnosticEntry Warn(string message = "Synthetic warning") =>
        Entry(ContentDiagnosticSeverity.Warning, message);

    private static ContentDiagnosticEntry Err(string message = "Synthetic error") =>
        Entry(ContentDiagnosticSeverity.Error, message);

    private static (ContentTestHost Host, FakeDraftCheck Check) Host()
    {
        var host = new ContentTestHost();
        var check = new FakeDraftCheck();
        _ = host.Context.Services.AddSingleton<IContentDraftCheck>(check);
        return (host, check);
    }

    private static IRenderedComponent<ContentEditPage> RenderNew(ContentTestHost host) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static IRenderedComponent<ContentEditPage> RenderEdit(ContentTestHost host) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static async Task FillNewAsync(IRenderedComponent<ContentEditPage> cut)
    {
        await cut.Find("#title").InputAsync(Value("First"));
        await cut.Find("#permalink").InputAsync(Value(" /first "));
        await cut.Find("#body").InputAsync(Value("Hello [x](/nope)"));
    }

    private static IElement ButtonByText(IRenderedComponent<ContentEditPage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent == text);

    private static async Task<bool> StoredAsync(ContentTestHost host, string path) =>
        await host.Store.GetAsync(new ContentPath(path), default) is not null;

    [Test]
    public async Task New_Save_ChecksTheNewPathBodyAndFormPermalink_ThenSaves()
    {
        var (host, check) = Host();
        using var h = host;
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        var call = await Assert.That(check.Calls).HasSingleItem();
        _ = await Assert.That(call.Path).IsEqualTo(new ContentPath("blog/first.md"));
        _ = await Assert.That(call.Markdown).IsEqualTo("Hello [x](/nope)");
        _ = await Assert.That(call.Permalink).IsEqualTo("/first");
        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsTrue();
    }

    [Test]
    public async Task Edit_Save_ChecksStoredPathWithTheFormPermalinkNotTheStoredOne()
    {
        var (host, check) = Host();
        using var h = host;
        _ = await host.SeedAsync("a", "Alpha", metadata: new Dictionary<string, object?> { ["permalink"] = "/stored" });
        var cut = RenderEdit(host);
        await cut.Find("#permalink").InputAsync(Value("/form"));

        await cut.Find("form").SubmitAsync();

        var call = await Assert.That(check.Calls).HasSingleItem();
        _ = await Assert.That(call.Path).IsEqualTo(new ContentPath("blog/a.md"));
        _ = await Assert.That(call.Permalink).IsEqualTo("/form");
    }

    [Test]
    public async Task Edit_EmptyPermalink_IsPassedAsNull()
    {
        var (host, check) = Host();
        using var h = host;
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);

        await cut.Find("form").SubmitAsync();

        var call = await Assert.That(check.Calls).HasSingleItem();
        _ = await Assert.That(call.Permalink).IsNull();
    }

    [Test]
    public async Task Error_BlocksSaving_ShowsSeverityAsText_AndKeepsInput()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Err("Permalink collides"), Warn()];
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsFalse();
        var alert = cut.Find("[role=alert]");
        _ = await Assert.That(alert.TextContent).Contains("Error");
        _ = await Assert.That(alert.TextContent).Contains("Permalink collides");
        _ = await Assert.That(alert.TextContent).Contains("Warning");
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(cut.Find("#title").GetAttribute("value")).IsEqualTo("First");
        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo("Hello [x](/nope)");
        _ = await Assert.That(cut.Find("#permalink").GetAttribute("value")).IsEqualTo(" /first ");
    }

    [Test]
    public async Task Error_AfterFixing_SavesOnNextTry()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Err()];
        var cut = RenderNew(host);
        await FillNewAsync(cut);
        await cut.Find("form").SubmitAsync();

        check.Result = () => [];
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsTrue();
    }

    [Test]
    public async Task Warning_ShowsDialog_BackKeepsInput_NothingStored()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Warn("Broken link /nope")];
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        var dialog = cut.Find("[role=alertdialog]");
        _ = await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        _ = await Assert.That(dialog.TextContent).Contains("Warning");
        _ = await Assert.That(dialog.TextContent).Contains("Broken link /nope");
        _ = await Assert.That(cut.Find("div[inert]")).IsNotNull();
        await ButtonByText(cut, "Back").ClickAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsFalse();
        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo("Hello [x](/nope)");
    }

    [Test]
    public async Task Warning_EscapeActsAsBack()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Warn()];
        var cut = RenderNew(host);
        await FillNewAsync(cut);
        await cut.Find("form").SubmitAsync();

        await cut.Find("[role=alertdialog]")
            .KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsFalse();
    }

    [Test]
    public async Task Warning_SaveAnyway_SavesWithoutCheckingAgain()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Warn()];
        var cut = RenderNew(host);
        await FillNewAsync(cut);
        await cut.Find("form").SubmitAsync();

        await ButtonByText(cut, "Save anyway").ClickAsync();

        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsTrue();
        _ = await Assert.That(check.Calls.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Warning_EditAfterBack_ChecksAgainOnNextSave()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Warn()];
        var cut = RenderNew(host);
        await FillNewAsync(cut);
        await cut.Find("form").SubmitAsync();
        await ButtonByText(cut, "Back").ClickAsync();
        await cut.Find("#body").InputAsync(Value("Changed"));

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(check.Calls.Count).IsEqualTo(2);
        _ = await Assert.That(check.Calls[1].Markdown).IsEqualTo("Changed");
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(1);
        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsFalse();
    }

    [Test]
    [Arguments("body")]
    [Arguments("permalink")]
    [Arguments("slug")]
    public async Task Warning_InputChangedBeforeConfirmation_ChecksAgainAndDoesNotSave(string field)
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Warn()];
        var cut = RenderNew(host);
        await FillNewAsync(cut);
        await cut.Find("form").SubmitAsync();
        // A client that ignores the inert state changes the input while the dialog is open.
        await cut.Find("#" + field).InputAsync(Value("changed"));

        await ButtonByText(cut, "Save anyway").ClickAsync();

        _ = await Assert.That(check.Calls.Count).IsEqualTo(2);
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(1);
        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsFalse();
        _ = await Assert.That(await StoredAsync(host, "blog/changed.md")).IsFalse();
    }

    [Test]
    public async Task Conflict_AfterConfirmedWarning_ShowsConflictDialog_AndOverwritesNothing()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [Warn()];
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        _ = await host.Store.SaveAsync(seeded with { Title = "Theirs" }, seeded.Version, default);
        await cut.Find("#title").InputAsync(Value("Mine"));
        await cut.Find("form").SubmitAsync();

        await ButtonByText(cut, "Save anyway").ClickAsync();

        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("Version conflict");
        _ = await Assert.That((await host.Store.GetAsync(seeded.Path, default))!.Title).IsEqualTo("Theirs");

        await ButtonByText(cut, "Overwrite").ClickAsync();
        await ButtonByText(cut, "Yes, overwrite").ClickAsync();

        _ = await Assert.That((await host.Store.GetAsync(seeded.Path, default))!.Title).IsEqualTo("Mine");
        _ = await Assert.That(check.Calls.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Conflict_OverwriteAfterCleanCheck_DoesNotCheckAgain()
    {
        var (host, check) = Host();
        using var h = host;
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        _ = await host.Store.SaveAsync(seeded with { Title = "Theirs" }, seeded.Version, default);
        await cut.Find("#title").InputAsync(Value("Mine"));
        await cut.Find("form").SubmitAsync();

        await ButtonByText(cut, "Overwrite").ClickAsync();
        await ButtonByText(cut, "Yes, overwrite").ClickAsync();

        _ = await Assert.That(check.Calls.Count).IsEqualTo(1);
        _ = await Assert.That((await host.Store.GetAsync(seeded.Path, default))!.Title).IsEqualTo("Mine");
    }

    [Test]
    public async Task Conflict_OverwriteAfterInputChange_ChecksAgain()
    {
        var (host, check) = Host();
        using var h = host;
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        _ = await host.Store.SaveAsync(seeded with { Title = "Theirs" }, seeded.Version, default);
        await cut.Find("#title").InputAsync(Value("Mine"));
        await cut.Find("form").SubmitAsync();
        check.Result = () => [Warn()];
        await cut.Find("#body").InputAsync(Value("Changed"));

        await ButtonByText(cut, "Overwrite").ClickAsync();
        await ButtonByText(cut, "Yes, overwrite").ClickAsync();

        _ = await Assert.That(check.Calls.Count).IsEqualTo(2);
        _ = await Assert.That((await host.Store.GetAsync(seeded.Path, default))!.Title).IsEqualTo("Theirs");
    }

    [Test]
    public async Task NoCheckRegistered_SavesAsToday_AndShowsNote()
    {
        using var host = new ContentTestHost();
        _ = host.Context.Services.RemoveAll<IContentDraftCheck>();
        var cut = RenderNew(host);
        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("not checked");
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsTrue();
    }

    [Test]
    public async Task CheckRegistered_ShowsNoNote()
    {
        var (host, _) = Host();
        using var h = host;

        var cut = RenderNew(host);

        _ = await Assert.That(cut.Markup).DoesNotContain("not checked");
    }

    [Test]
    [Arguments(typeof(InvalidOperationException))]
    [Arguments(typeof(OperationCanceledException))]
    public async Task CheckFails_ShowsError_KeepsInput_SavesNothing_AndRetryWorks(Type exception)
    {
        var host = new ContentTestHost();
        using var h = host;
        var fail = true;
        _ = host.Context.Services.AddSingleton<IContentDraftCheck>(new ThrowingCheck(() => fail, exception));
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("could not be completed");
        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsFalse();
        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo("Hello [x](/nope)");

        fail = false;
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(await StoredAsync(host, "blog/first.md")).IsTrue();
    }

    private sealed class ThrowingCheck(Func<bool> fail, Type exception) : IContentDraftCheck
    {
        public ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckAsync(
            ContentPath path,
            string markdown,
            string? permalink,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            return fail()
                ? throw (Exception)Activator.CreateInstance(exception)!
                : ValueTask.FromResult<IReadOnlyList<ContentDiagnosticEntry>>([]);
        }

        public ValueTask<IReadOnlyList<ContentDiagnosticEntry>> CheckPublishAtAsync(
            ContentPath path,
            string? publishAt,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult<IReadOnlyList<ContentDiagnosticEntry>>([]);
    }

    [Test]
    [Arguments(ContentDiagnosticSeverity.Error)]
    [Arguments(ContentDiagnosticSeverity.Warning)]
    public async Task HostileEntryText_IsRenderedAsText(ContentDiagnosticSeverity severity)
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () =>
            [
                Entry(severity, "\"><script>alert(1)</script>", "javascript:alert(1)"),
                Entry(severity, "<img src=x onerror=alert(1)> javascript:alert(1)"),
            ];
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.FindAll("script")).IsEmpty();
        _ = await Assert.That(cut.FindAll("img")).IsEmpty();
        _ = await Assert.That(cut.FindAll("[onerror]")).IsEmpty();
        _ = await Assert.That(cut.FindAll("li a")).IsEmpty();
        _ = await Assert.That(cut.Markup).Contains("&lt;script&gt;alert(1)&lt;/script&gt;");
        _ = await Assert.That(cut.Markup).Contains("javascript:alert(1)");
    }

    [Test]
    public async Task ManyEntries_AreCappedAndCounted()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [.. Enumerable.Range(0, 60).Select(i => Warn($"Problem {i}"))];
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog] li").Count).IsEqualTo(50);
        _ = await Assert.That(cut.Markup).Contains("60 findings");
        _ = await Assert.That(cut.Markup).Contains("Showing the first 50 of 60 findings.");
    }

    [Test]
    public async Task FewEntries_ShowNoCapNote_AndNoPositionWhenUnknown()
    {
        var (host, check) = Host();
        using var h = host;
        check.Result = () => [new(ContentDiagnosticSeverity.Warning, "C", "blog/first.md", null, null, "No position")];
        var cut = RenderNew(host);
        await FillNewAsync(cut);

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Markup).DoesNotContain("Showing the first");
        _ = await Assert.That(cut.Find("[role=alertdialog] li").TextContent).IsEqualTo("Warning: C - No position");
    }
}
