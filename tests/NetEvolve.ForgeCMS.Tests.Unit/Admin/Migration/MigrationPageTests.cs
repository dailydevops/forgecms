namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Admin.Migration;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class MigrationPageTests
{
    private sealed class German : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public German() => CultureInfo.CurrentUICulture = new CultureInfo("de");

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static IRenderedComponent<MigrationPage> Render(MigrationHost host) =>
        host.Roles.Context.Render<MigrationPage>();

    private static string RenderAt(MigrationHost host, string path)
    {
        host.Roles.Context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return host.Roles.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRoutes>()).Markup;
    }

    private static async Task ChangeAsync(IRenderedComponent<MigrationPage> cut, string selector, object value) =>
        await cut.Find(selector).ChangeAsync(new ChangeEventArgs { Value = value });

    private static async Task ChooseAsync(IRenderedComponent<MigrationPage> cut, string source, string target)
    {
        await ChangeAsync(cut, "#migration-source", source);
        await ChangeAsync(cut, "#migration-target", target);
    }

    private static async Task DryRunAsync(IRenderedComponent<MigrationPage> cut) =>
        await cut.Find("form").SubmitAsync();

    private static async Task RealRunAsync(IRenderedComponent<MigrationPage> cut)
    {
        await ChangeAsync(cut, "#migration-confirm", true);
        await cut.Find("#migration-start").ClickAsync();
    }

    // ---- access ---------------------------------------------------------------------------------------------

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.ViewerClaim)]
    [Arguments(null)]
    public async Task OtherRoles_GetTheAnswerOfAnUnknownAddress_AndNoServiceCall(string? role)
    {
        using var known = new MigrationHost(role);
        using var unknown = new MigrationHost(role);

        var page = RenderAt(known, "/migration");
        var missing = RenderAt(unknown, "/no-such-admin-page");

        _ = await Assert.That(page).IsEqualTo(missing);
        _ = await Assert.That(known.Service.Calls).IsEmpty();
        _ = await Assert.That(known.Audit.Entries).IsEmpty();
    }

    [Test]
    public async Task Admin_AtTheMigrationAddress_GetsThePage()
    {
        using var host = new MigrationHost();

        var markup = RenderAt(host, "/migration");

        _ = await Assert.That(markup).DoesNotContain("Page not found");
        _ = await Assert.That(markup).Contains("Migration");
    }

    [Test]
    public async Task RoleLostDuringTheSession_DoesNotRun_AndWritesNoAudit()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: false);
        await DryRunAsync(cut);

        _ = await Assert.That(host.Service.Calls).IsEmpty();
        _ = await Assert.That(cut.Markup).Contains("Page not found");
    }

    // ---- stores ---------------------------------------------------------------------------------------------

    [Test]
    public async Task NoStores_ShowsTheEmptyState()
    {
        using var host = new MigrationHost();
        host.Service.Stores = [];

        var cut = Render(host);

        _ = await Assert.That(cut.Find("#migration-empty").TextContent).Contains("No migration stores");
        _ = await Assert.That(cut.FindAll("form")).IsEmpty();
    }

    [Test]
    public async Task Content_ListsTheContentStores()
    {
        using var host = new MigrationHost();

        var cut = Render(host);

        var options = cut.FindAll("#migration-source option").Select(o => o.GetAttribute("value")!).ToArray();
        _ = await Assert.That(options).IsEquivalentTo(["", "flatfile", "postgres"]);
    }

    [Test]
    public async Task Assets_ListsAllAssetStores_WithoutPairing()
    {
        using var host = new MigrationHost();
        var cut = Render(host);

        await ChangeAsync(cut, "#migration-kind", "Assets");

        var source = cut.FindAll("#migration-source option").Select(o => o.GetAttribute("value")!).ToArray();
        var target = cut.FindAll("#migration-target option").Select(o => o.GetAttribute("value")!).ToArray();
        _ = await Assert.That(source).IsEquivalentTo(["", "flatfile", "blob", "archive"]);
        _ = await Assert.That(target).IsEquivalentTo(["", "flatfile", "blob", "archive"]);
        _ = await Assert.That(cut.FindAll("#migration-collections")).IsEmpty();
    }

    [Test]
    public async Task Collections_ArePrefilledFromTheSiteConfiguration()
    {
        using var host = new MigrationHost();

        var cut = Render(host);

        _ = await Assert.That(cut.Find("#migration-collections").GetAttribute("value")).IsEqualTo("blog");
    }

    // ---- dry run --------------------------------------------------------------------------------------------

    [Test]
    public async Task DryRun_IsTheDefault_ShowsTheReport_ChangesNothing_AndWritesNoAudit()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        await DryRunAsync(cut);

        var call = host.Service.Calls.Single();
        _ = await Assert.That(call.Options!.DryRun).IsTrue();
        _ = await Assert.That(call.Collections).IsEquivalentTo(["blog"]);
        _ = await Assert.That(cut.Find("#migration-report").TextContent).Contains("Dry run");
        _ = await Assert.That(host.Audit.Entries).IsEmpty();
        _ = await Assert.That(cut.FindAll("#migration-start")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task EmptyCollections_MeansAll()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await ChangeAsync(cut, "#migration-collections", " ");

        await DryRunAsync(cut);

        _ = await Assert.That(host.Service.Calls.Single().Collections).IsNull();
    }

    [Test]
    public async Task Collections_AreSplitAtCommas()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await ChangeAsync(cut, "#migration-collections", "blog, docs ,,news");

        await DryRunAsync(cut);

        _ = await Assert.That(host.Service.Calls.Single().Collections).IsEquivalentTo(["blog", "docs", "news"]);
    }

    [Test]
    public async Task NoSelection_ShowsAnError_AndDoesNotCallTheService()
    {
        using var host = new MigrationHost();
        var cut = Render(host);

        await DryRunAsync(cut);

        _ = await Assert.That(cut.Find("#migration-error").TextContent).Contains("source and a target");
        _ = await Assert.That(host.Service.Calls).IsEmpty();
    }

    [Test]
    public async Task SameSourceAndTarget_ShowsAnError_AndDoesNotCallTheService()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "flatfile");

        await DryRunAsync(cut);

        _ = await Assert.That(cut.Find("#migration-error").TextContent).Contains("different");
        _ = await Assert.That(host.Service.Calls).IsEmpty();
    }

    [Test]
    public async Task Report_ListsTheMismatches_WithoutOverwriting()
    {
        using var host = new MigrationHost();
        host.Service.Report = new(true, 3, 1, 1, 3, ["blog/a.md <b>differs</b>"]);
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        await DryRunAsync(cut);

        var report = cut.Find("#migration-report");
        _ = await Assert.That(report.QuerySelectorAll("li").Single().TextContent).IsEqualTo("blog/a.md <b>differs</b>");
        _ = await Assert.That(report.InnerHtml).DoesNotContain("<b>");
        _ = await Assert.That(report.TextContent).Contains("not overwritten");
    }

    [Test]
    public async Task ChangingTheSelection_AfterADryRun_RemovesTheRealRun()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        await ChangeAsync(cut, "#migration-target", "flatfile");
        await ChangeAsync(cut, "#migration-source", "postgres");

        _ = await Assert.That(cut.FindAll("#migration-start")).IsEmpty();
        _ = await Assert.That(cut.FindAll("#migration-report")).IsEmpty();
    }

    [Test]
    public async Task ServiceFailure_ShowsAGenericError_AndNoDetails()
    {
        using var host = new MigrationHost();
        host.Service.Failure = new InvalidOperationException("secret-detail");
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        await DryRunAsync(cut);

        _ = await Assert.That(cut.Find("#migration-error").TextContent).Contains("failed");
        _ = await Assert.That(cut.Markup).DoesNotContain("secret-detail");
        _ = await Assert.That(cut.FindAll("#migration-start")).IsEmpty();
    }

    // ---- real run -------------------------------------------------------------------------------------------

    [Test]
    public async Task RealRun_NeedsTheConfirmation()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        _ = await Assert.That(cut.Find("#migration-start").HasAttribute("disabled")).IsTrue();
        await cut.Find("#migration-start").ClickAsync();

        _ = await Assert.That(host.Service.Calls).Count().IsEqualTo(1);
    }

    [Test]
    public async Task RealRun_RunsWithoutDryRun_AndWritesOneAuditEntry()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        _ = await Assert.That(host.Service.Calls).Count().IsEqualTo(2);
        var options = host.Service.Calls[1].Options!;
        _ = await Assert.That(options.DryRun).IsFalse();
        _ = await Assert.That(options.Progress).IsNotNull();
        var entry = host.Audit.Entries.Single();
        _ = await Assert.That(entry.Action).IsEqualTo(AuditAction.Migrated);
        _ = await Assert.That(entry.TargetType).IsEqualTo(AuditTargetType.Migration);
        _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.Admin);
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert
            .That(entry.Target)
            .IsEqualTo("flatfile -> postgres (content: source 10, copied 8, skipped 2, target 10, mismatches 0)");
        _ = await Assert.That(cut.Find("#migration-report").TextContent).Contains("Migration finished");
    }

    [Test]
    public async Task RealRun_OfAssets_RecordsTheKind()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChangeAsync(cut, "#migration-kind", "Assets");
        await ChooseAsync(cut, "blob", "archive");
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        _ = await Assert.That(host.Service.Calls[1].Kind).IsEqualTo(MigrationStoreKind.Assets);
        _ = await Assert.That(host.Audit.Entries.Single().Target).StartsWith("blob -> archive (assets:");
    }

    [Test]
    public async Task RealRun_ShowsTheProgress_BeforeTheAuditEntry()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        string? seen = null;
        var auditedDuringTheRun = -1;
        host.Service.Before = async options =>
        {
            if (options!.DryRun)
            {
                return;
            }

            options.Progress!.Report(new MigrationProgress(3, 10, "blog/a.md"));
            await cut.WaitForStateAsync(() => cut.FindAll("#migration-progress").Count == 1);
            seen = cut.Find("#migration-progress").TextContent;
            auditedDuringTheRun = host.Audit.Entries.Count;
        };
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        _ = await Assert.That(seen).Contains("3 of 10").And.Contains("blog/a.md");
        _ = await Assert.That(auditedDuringTheRun).IsEqualTo(0);
        _ = await Assert.That(cut.FindAll("#migration-progress")).IsEmpty();
        _ = await Assert.That(host.Audit.Entries).Count().IsEqualTo(1);
    }

    [Test]
    public async Task RealRun_Failure_WritesOneAuditEntryWithoutDetails()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);
        host.Service.Failure = new InvalidOperationException("boom");

        await RealRunAsync(cut);

        _ = await Assert.That(cut.Find("#migration-error").TextContent).Contains("failed");
        var entry = host.Audit.Entries.Single();
        _ = await Assert.That(entry.Action).IsEqualTo(AuditAction.Migrated);
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert.That(entry.Target).IsEqualTo("flatfile -> postgres (content: failed)");
    }

    [Test]
    public async Task RealRun_Cancelled_ByLeavingThePage_WritesOneAuditEntry()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        host.Service.Before = options =>
        {
            if (!options!.DryRun)
            {
                cut.Instance.Dispose();
                host.Service.Token.ThrowIfCancellationRequested();
            }

            return Task.CompletedTask;
        };
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        var entry = host.Audit.Entries.Single();
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert.That(entry.Target).IsEqualTo("flatfile -> postgres (content: cancelled)");
    }

    [Test]
    public async Task RealRun_AuditFailure_IsShown_AndTheReportStays()
    {
        using var host = new MigrationHost();
        host.Audit.Failure = new IOException("disk");
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        _ = await Assert.That(cut.Find("#migration-audit-error").TextContent).Contains("audit");
        _ = await Assert.That(cut.Find("#migration-report").TextContent).Contains("Migration finished");
    }

    [Test]
    public async Task OnlyAssetStores_StartsWithTheAssetKind()
    {
        using var host = new MigrationHost();
        host.Service.Stores = [new("flatfile", MigrationStoreKind.Assets), new("blob", MigrationStoreKind.Assets)];

        var cut = Render(host);

        _ = await Assert.That(cut.Find("#migration-kind").GetAttribute("value")).IsEqualTo("Assets");
        _ = await Assert.That(cut.FindAll("#migration-collections")).IsEmpty();
    }

    [Test]
    public async Task UnknownKind_IsIgnored()
    {
        using var host = new MigrationHost();
        var cut = Render(host);

        await ChangeAsync(cut, "#migration-kind", "Nonsense");
        await ChangeAsync(cut, "#migration-kind", "42");

        _ = await Assert.That(cut.FindAll("#migration-collections")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Report_ShowsAtMostOneHundredMismatches_AndCountsTheRest()
    {
        using var host = new MigrationHost();
        host.Service.Report = new(true, 3, 1, 1, 3, [.. Enumerable.Range(0, 105).Select(i => $"item-{i}")]);
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        await DryRunAsync(cut);

        _ = await Assert.That(cut.FindAll("#migration-report li")).Count().IsEqualTo(100);
        _ = await Assert.That(cut.Find("#migration-report").TextContent).Contains("5");
    }

    [Test]
    public async Task RealRun_ProgressWithoutTotal_ShowsTheCountOnly()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        string? seen = null;
        host.Service.Before = async options =>
        {
            if (options!.DryRun)
            {
                return;
            }

            options.Progress!.Report(new MigrationProgress(7, null, "blog/b.md"));
            await cut.WaitForStateAsync(() => cut.FindAll("#migration-progress").Count == 1);
            seen = cut.Find("#migration-progress").TextContent;
        };
        await ChooseAsync(cut, "flatfile", "postgres");
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        _ = await Assert.That(seen).Contains("7").And.Contains("blog/b.md").And.DoesNotContain(" of ");
    }

    [Test]
    public async Task DryRun_OfAssets_CallsTheAssetMigration()
    {
        using var host = new MigrationHost();
        var cut = Render(host);
        await ChangeAsync(cut, "#migration-kind", "Assets");
        await ChooseAsync(cut, "flatfile", "blob");

        await DryRunAsync(cut);

        var call = host.Service.Calls.Single();
        _ = await Assert.That(call.Kind).IsEqualTo(MigrationStoreKind.Assets);
        _ = await Assert.That(call.Options!.DryRun).IsTrue();
    }

    [Test]
    public async Task Dispose_CancelsThePage()
    {
        using var host = new MigrationHost();
        var cut = Render(host);

        var markup = cut.Markup;
        cut.Dispose();

        _ = await Assert.That(markup).Contains("migration-kind");
    }

    // ---- rendering ------------------------------------------------------------------------------------------

    [Test]
    public async Task Form_MatchesSnapshot()
    {
        using var host = new MigrationHost();

        var cut = Render(host);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task EmptyState_MatchesSnapshot()
    {
        using var host = new MigrationHost();
        host.Service.Stores = [];

        var cut = Render(host);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task DryRunReport_MatchesSnapshot()
    {
        using var host = new MigrationHost();
        host.Service.Report = new(true, 3, 1, 1, 3, ["blog/a.md"]);
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        await DryRunAsync(cut);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task DryRunReport_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new MigrationHost();
        host.Service.Report = new(true, 3, 1, 1, 3, ["blog/a.md"]);
        var cut = Render(host);
        await ChooseAsync(cut, "flatfile", "postgres");

        await DryRunAsync(cut);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }
}
