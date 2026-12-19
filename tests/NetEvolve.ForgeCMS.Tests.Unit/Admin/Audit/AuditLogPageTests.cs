namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;

using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Admin.Audit;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class AuditLogPageTests
{
    private static IRenderedComponent<AuditLogPage> Render(AuditHost host) => host.Roles.Context.Render<AuditLogPage>();

    // The router adds an inert <blazor-focus-on-navigate> element after a found page and none after "not found"; the
    // element is not part of what the page answers (it is shell code, outside the audit folder), so it and the
    // indentation of the markup are removed before two answers are compared. Everything else must be equal.
    private static string RenderAt(AuditHost host, string path)
    {
        host.Roles.Context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        var markup = Wrapped<AdminRoutes>(host).Markup;
        markup = Regex.Replace(markup, "<blazor-focus-on-navigate[^>]*></blazor-focus-on-navigate>", string.Empty);
        return Regex.Replace(markup, @"\s+", " ").Replace("> <", "><", StringComparison.Ordinal).Trim();
    }

    private static IRenderedComponent<CascadingAuthenticationState> Wrapped<TComponent>(AuditHost host)
        where TComponent : IComponent =>
        host.Roles.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<TComponent>());

    private static void Fill(IRenderedComponent<AuditLogPage> cut, string id, string value) =>
        cut.Find($"#{id}").Change(value);

    private static async Task ApplyAsync(IRenderedComponent<AuditLogPage> cut) => await cut.Find("form").SubmitAsync();

    private static async Task ClickAsync(IRenderedComponent<AuditLogPage> cut, string text) =>
        await cut.FindAll("button").Single(b => b.TextContent == text).ClickAsync();

    private static AuditPage Page(bool hasMore = false, params AuditEntry[] entries) => new(entries, hasMore);

    // ---- access: every role -------------------------------------------------------------------------------

    [Test]
    public async Task Admin_SeesTheEntries()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ => Page(false, AuditHost.Entry());

        var cut = Render(host);

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);
        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.ViewerClaim)]
    [Arguments(null)]
    public async Task OtherRoles_GetTheAnswerOfAnUnknownAddress_AndNoStoreCall(string? role)
    {
        using var known = new AuditHost(role);
        using var unknown = new AuditHost(role);

        var audit = RenderAt(known, "/audit");
        var missing = RenderAt(unknown, "/no-such-admin-page");

        _ = await Assert.That(audit).IsEqualTo(missing);
        _ = await Assert.That(audit).Contains("Page not found");
        _ = await Assert.That(known.Store.Queries).IsEmpty();
    }

    [Test]
    public async Task Admin_AtTheAuditAddress_DoesNotGetTheNotFoundAnswer()
    {
        using var host = new AuditHost();

        var markup = RenderAt(host, "/audit");

        _ = await Assert.That(markup).DoesNotContain("Page not found");
        _ = await Assert.That(markup).Contains("Audit log");
    }

    [Test]
    public async Task AuthorizerThatThrows_MeansNotFound_AndNoStoreCall()
    {
        using var host = new AuditHost(throwingAuthorizer: true);

        var markup = RenderAt(host, "/audit");

        _ = await Assert.That(markup).Contains("Page not found");
        _ = await Assert.That(markup).DoesNotContain("authorizer-secret");
        _ = await Assert.That(host.Store.Queries).IsEmpty();
    }

    [Test]
    public async Task Page_HasNoParameterThatARequestCouldFill()
    {
        var parameters = typeof(AuditLogPage)
            .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.GetCustomAttributes().Any(a => a is ParameterAttribute or SupplyParameterFromQueryAttribute))
            .ToArray();

        _ = await Assert.That(parameters).IsEmpty();
    }

    // ---- right revoked during the session -----------------------------------------------------------------

    [Test]
    public async Task RightRevokedBetweenTwoPageChanges_NoStoreCallAfterIt()
    {
        using var host = new AuditHost();
        host.Store.Respond = q => Page(true, AuditHost.Entry($"e{q.Skip}"));
        var cut = Render(host);
        await ClickAsync(cut, "Next");
        var before = host.Store.Queries.Count;
        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: false);

        await ClickAsync(cut, "Next");

        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(before);
        _ = await Assert.That(cut.Markup).Contains("Page not found");
        _ = await Assert.That(cut.FindAll("table")).IsEmpty();
    }

    [Test]
    public async Task RightRevokedBeforeAFilterChange_NoStoreCall()
    {
        using var host = new AuditHost();
        var cut = Render(host);
        var before = host.Store.Queries.Count;
        host.Roles.State.Replace("author-1", RoleHost.EditorClaim, raise: false);
        Fill(cut, "audit-subject", "user-1");

        await ApplyAsync(cut);

        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(before);
        _ = await Assert.That(cut.Markup).Contains("Page not found");
    }

    [Test]
    public async Task RightRevokedBeforeAnInvalidFilterChange_AlsoShowsNotFound()
    {
        using var host = new AuditHost();
        var cut = Render(host);
        host.Roles.State.Replace("author-1", RoleHost.EditorClaim, raise: false);
        Fill(cut, "audit-subject", "bad id");

        await ApplyAsync(cut);

        _ = await Assert.That(cut.Markup).Contains("Page not found");
        _ = await Assert.That(cut.Markup).DoesNotContain("not valid");
    }

    [Test]
    public async Task RightRevokedBeforePrevious_NoStoreCall()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ => Page(true, AuditHost.Entry());
        var cut = Render(host);
        await ClickAsync(cut, "Next");
        var before = host.Store.Queries.Count;
        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: false);

        await ClickAsync(cut, "Previous");

        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(before);
    }

    // ---- rendering ----------------------------------------------------------------------------------------

    [Test]
    public async Task Table_HasTheEightColumnsInOrder_WithPlainValues()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ =>
            Page(
                false,
                AuditHost.Entry(
                    subject: "user-with-a-long-identifier-1",
                    target: "docs/a.md",
                    targetId: "tid-1",
                    version: "ver-1",
                    action: AuditAction.Deleted,
                    type: AuditTargetType.Settings
                )
            );

        var cut = Render(host);

        var headers = cut.FindAll("th[scope=col]").Select(h => h.TextContent).ToArray();
        _ = await Assert
            .That(headers)
            .IsEquivalentTo(["Time", "Source", "User ID", "Action", "Target type", "Path", "Target ID", "Version"]);
        var cells = cut.FindAll("tbody td").Select(c => c.TextContent).ToArray();
        _ = await Assert
            .That(cells)
            .IsEquivalentTo([
                "2031-05-06 07:08:09 UTC",
                "Admin",
                "user-with-a-long-identifier-1",
                "Deleted",
                "Settings",
                "docs/a.md",
                "tid-1",
                "ver-1",
            ]);
        _ = await Assert.That(cut.FindAll("tbody a")).IsEmpty();
    }

    [Test]
    public async Task EntryWithoutSubject_ShowsPlaceholder_AndFileSystemIsLabeledInWords()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ =>
            Page(false, AuditHost.Entry(subject: null, targetId: null, version: null, source: AuditSource.FileSystem));

        var cut = Render(host);

        var cells = cut.FindAll("tbody td").Select(c => c.TextContent).ToArray();
        _ = await Assert.That(cells[1]).IsEqualTo("File system");
        _ = await Assert.That(cells[2]).IsEqualTo("(no user)");
        _ = await Assert.That(cells[6]).IsEqualTo(string.Empty);
        _ = await Assert.That(cells[7]).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task HostileValues_AreRenderedEncodedAsText()
    {
        using var host = new AuditHost();
        const string path = "<script>alert(1)</script>";
        const string id = "\"><img src=x onerror=alert(1)>";
        const string version = "<a href=\"javascript:alert(1)\">v</a>";
        host.Store.Respond = _ =>
            Page(false, AuditHost.Entry(subject: "<b>user</b>", target: path, targetId: id, version: version));

        var cut = Render(host);

        var cells = cut.FindAll("tbody td").Select(c => c.TextContent).ToArray();
        _ = await Assert.That(cells[2]).IsEqualTo("<b>user</b>");
        _ = await Assert.That(cells[5]).IsEqualTo(path);
        _ = await Assert.That(cells[6]).IsEqualTo(id);
        _ = await Assert.That(cells[7]).IsEqualTo(version);
        _ = await Assert.That(cut.FindAll("tbody td *")).IsEmpty();
        _ = await Assert.That(cut.FindAll("script, img, a, b")).IsEmpty();
    }

    [Test]
    public async Task Render_ShowsTheBoundedSearchHint_AndTheUtcNote()
    {
        using var host = new AuditHost();

        var cut = Render(host);

        _ = await Assert.That(cut.Markup).Contains("bounded part of a very large log");
        _ = await Assert.That(cut.Markup).Contains("All times are in UTC.");
        _ = await Assert.That(cut.Markup).Contains("No entries match.");
    }

    // ---- UTC ------------------------------------------------------------------------------------------------

    [Test]
    [Arguments("en", "Audit log")]
    [Arguments("de", "Audit-Protokoll")]
    public async Task Times_AreUtcAndInvariant_InBothLanguages(string culture, string title)
    {
        var previous = CultureInfo.CurrentUICulture;
        var previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            using var host = new AuditHost();
            host.Store.Respond = _ =>
                Page(false, AuditHost.Entry(at: new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.FromHours(2))));

            var cut = Render(host);

            _ = await Assert.That(cut.Find("h1").TextContent).IsEqualTo(title);
            _ = await Assert.That(cut.FindAll("tbody td")[0].TextContent).IsEqualTo("2031-05-06 05:08:09 UTC");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Test]
    public async Task German_ShowsGermanTexts_ForColumnsValuesAndMessages()
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("de");
        try
        {
            using var host = new AuditHost();
            host.Store.Respond = _ =>
                Page(
                    false,
                    AuditHost.Entry(subject: null, source: AuditSource.FileSystem, action: AuditAction.Created)
                );

            var cut = Render(host);

            _ = await Assert.That(cut.Markup).Contains("Dateisystem");
            _ = await Assert.That(cut.Markup).Contains("Alle Zeiten sind in UTC.");
            _ = await Assert.That(cut.Markup).Contains("Angelegt");
            _ = await Assert.That(cut.Markup).DoesNotContain("File system");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // ---- filters --------------------------------------------------------------------------------------------

    [Test]
    public async Task Apply_PassesTheFilterToTheStore_InUtc()
    {
        using var host = new AuditHost();
        var cut = Render(host);
        Fill(cut, "audit-from", "2031-05-06T07:08");
        Fill(cut, "audit-to", "2031-05-06T07:09:30");
        Fill(cut, "audit-subject", "user-1");
        Fill(cut, "audit-type", "Asset");

        await ApplyAsync(cut);

        var query = host.Store.Queries[^1];
        _ = await Assert.That(query.From).IsEqualTo(new DateTimeOffset(2031, 5, 6, 7, 8, 0, TimeSpan.Zero));
        _ = await Assert.That(query.To).IsEqualTo(new DateTimeOffset(2031, 5, 6, 7, 9, 30, TimeSpan.Zero));
        _ = await Assert.That(query.SubjectId).IsEqualTo("user-1");
        _ = await Assert.That(query.TargetType).IsEqualTo(AuditTargetType.Asset);
        _ = await Assert.That(query.PageSize).IsEqualTo(50);
        _ = await Assert.That(query.Skip).IsEqualTo(0);
    }

    [Test]
    public async Task Apply_EmptyFields_MeansNoFilter_AndResetsToPageOne()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ => Page(true, AuditHost.Entry());
        var cut = Render(host);
        await ClickAsync(cut, "Next");

        await ApplyAsync(cut);

        var query = host.Store.Queries[^1];
        _ = await Assert.That(query.Skip).IsEqualTo(0);
        _ = await Assert.That(query.From).IsNull();
        _ = await Assert.That(query.To).IsNull();
        _ = await Assert.That(query.SubjectId).IsNull();
        _ = await Assert.That(query.TargetType).IsNull();
        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("Page 1");
    }

    [Test]
    [Arguments("audit-from", "not a date", "start time")]
    [Arguments("audit-to", "2031-13-40T00:00", "end time")]
    [Arguments("audit-from", "2031-05-06", "start time")]
    [Arguments("audit-subject", "has space", "user ID")]
    [Arguments("audit-subject", "tab\there", "user ID")]
    [Arguments("audit-type", "Bogus", "target type")]
    [Arguments("audit-type", "99", "target type")]
    public async Task Apply_InvalidInput_GivesMessage_AndNoStoreCall(string field, string value, string expected)
    {
        using var host = new AuditHost();
        var cut = Render(host);
        var before = host.Store.Queries.Count;
        Fill(cut, field, value);

        await ApplyAsync(cut);

        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(before);
        _ = await Assert.That(cut.Find("#audit-filter-error").GetAttribute("role")).IsEqualTo("alert");
        _ = await Assert.That(cut.Find("#audit-filter-error").TextContent).Contains(expected);
    }

    [Test]
    public async Task Apply_SubjectIdTooLong_GivesMessage_AndNoStoreCall()
    {
        using var host = new AuditHost();
        var cut = Render(host);
        var before = host.Store.Queries.Count;
        Fill(cut, "audit-subject", new string('a', 257));

        await ApplyAsync(cut);

        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(before);
        _ = await Assert.That(cut.Find("#audit-filter-error").TextContent).Contains("user ID");
    }

    [Test]
    public async Task Apply_SubjectIdAtMaximumLength_IsAccepted()
    {
        using var host = new AuditHost();
        var cut = Render(host);
        Fill(cut, "audit-subject", new string('a', 256));

        await ApplyAsync(cut);

        _ = await Assert.That(host.Store.Queries[^1].SubjectId!.Length).IsEqualTo(256);
        _ = await Assert.That(cut.FindAll("#audit-filter-error")).IsEmpty();
    }

    [Test]
    [Arguments("2031-05-06T07:08", "2031-05-06T07:08", false)]
    [Arguments("2031-05-06T07:08", "2031-05-06T07:07", false)]
    [Arguments("2031-05-06T07:08", "2031-05-06T07:08:01", true)]
    public async Task Apply_ToMustBeAfterFrom(string from, string to, bool valid)
    {
        using var host = new AuditHost();
        var cut = Render(host);
        var before = host.Store.Queries.Count;
        Fill(cut, "audit-from", from);
        Fill(cut, "audit-to", to);

        await ApplyAsync(cut);

        _ = await Assert.That(host.Store.Queries.Count).IsEqualTo(valid ? before + 1 : before);
        _ = await Assert.That(cut.FindAll("#audit-filter-error").Count).IsEqualTo(valid ? 0 : 1);
    }

    [Test]
    public async Task Apply_AfterAnInvalidInput_ClearsTheMessageWhenTheInputIsFixed()
    {
        using var host = new AuditHost();
        var cut = Render(host);
        Fill(cut, "audit-subject", "bad id");
        await ApplyAsync(cut);
        Fill(cut, "audit-subject", "good-id");

        await ApplyAsync(cut);

        _ = await Assert.That(cut.FindAll("#audit-filter-error")).IsEmpty();
    }

    [Test]
    public async Task EditedButNotAppliedFilter_DoesNotChangeThePaging()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ => Page(true, AuditHost.Entry());
        var cut = Render(host);
        Fill(cut, "audit-subject", "user-1");
        await ApplyAsync(cut);
        Fill(cut, "audit-subject", "someone-else");

        await ClickAsync(cut, "Next");

        _ = await Assert.That(host.Store.Queries[^1].SubjectId).IsEqualTo("user-1");
        _ = await Assert.That(host.Store.Queries[^1].Skip).IsEqualTo(50);
    }

    // ---- paging ---------------------------------------------------------------------------------------------

    [Test]
    public async Task Paging_UsesPageSize50_AndHasMore()
    {
        using var host = new AuditHost();
        host.Store.Respond = q => Page(q.Skip < 100, AuditHost.Entry());
        var cut = Render(host);

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("Page 1");
        _ = await Assert.That(PreviousDisabled(cut)).IsTrue();
        _ = await Assert.That(NextDisabled(cut)).IsFalse();

        await ClickAsync(cut, "Next");
        _ = await Assert.That(host.Store.Queries[^1].Skip).IsEqualTo(50);
        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("Page 2");
        _ = await Assert.That(PreviousDisabled(cut)).IsFalse();

        await ClickAsync(cut, "Next");
        _ = await Assert.That(host.Store.Queries[^1].Skip).IsEqualTo(100);
        _ = await Assert.That(NextDisabled(cut)).IsTrue();

        await ClickAsync(cut, "Previous");
        _ = await Assert.That(host.Store.Queries[^1].Skip).IsEqualTo(50);
        _ = await Assert.That(cut.FindAll("[role=status]").Single().TextContent).DoesNotContain("total");
    }

    [Test]
    public async Task Paging_AtTheSkipLimit_NextIsDisabled_WithANoteToNarrowTheFilter()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ => Page(true, AuditHost.Entry());
        var cut = Render(host);
        _ = await Assert.That(cut.FindAll("#audit-skip-limit")).IsEmpty();
        await cut.InvokeAsync(() =>
            typeof(AuditLogPage)
                .GetField("_page", BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(cut.Instance, 20_000)
        );

        await ClickAsync(cut, "Next");

        _ = await Assert.That(host.Store.Queries[^1].Skip).IsEqualTo(AuditQuery.MaxSkip);
        _ = await Assert.That(NextDisabled(cut)).IsTrue();
        _ = await Assert.That(cut.Find("#audit-skip-limit").TextContent).Contains("Narrow the filter");
    }

    // ---- failures -------------------------------------------------------------------------------------------

    [Test]
    public async Task StoreThatThrows_ShowsNeutralAlert_WithoutExceptionText_AndStaysUsable()
    {
        using var host = new AuditHost();
        host.Store.Failure = new IOException("disk-secret /var/audit");

        var cut = Render(host);

        var alert = cut.Find("#audit-read-error");
        _ = await Assert.That(alert.GetAttribute("role")).IsEqualTo("alert");
        _ = await Assert.That(alert.TextContent).Contains("could not be read");
        _ = await Assert.That(cut.Markup).DoesNotContain("disk-secret");
        _ = await Assert.That(cut.FindAll("form").Count).IsEqualTo(1);

        host.Store.Failure = null;
        host.Store.Respond = _ => Page(false, AuditHost.Entry());
        await ApplyAsync(cut);
        _ = await Assert.That(cut.FindAll("#audit-read-error")).IsEmpty();
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(1);
    }

    [Test]
    public async Task FailedPageChange_KeepsThePageNumber()
    {
        using var host = new AuditHost();
        host.Store.Respond = _ => Page(true, AuditHost.Entry());
        var cut = Render(host);
        host.Store.Failure = new InvalidOperationException("boom");

        await ClickAsync(cut, "Next");

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("Page 1");
        _ = await Assert.That(cut.Find("#audit-read-error").TextContent).DoesNotContain("boom");
    }

    // ---- navigation entry -----------------------------------------------------------------------------------

    [Test]
    [Arguments(RoleHost.AdminClaim, true)]
    [Arguments(RoleHost.EditorClaim, false)]
    [Arguments(RoleHost.AuthorClaim, false)]
    [Arguments(RoleHost.ViewerClaim, false)]
    public async Task Navigation_OnlyAdminSeesTheEntry(string role, bool visible)
    {
        using var host = new AuditHost(role);

        var cut = host.Roles.Context.Render<AuditNav>();

        _ = await Assert.That(cut.FindAll("a").Count).IsEqualTo(visible ? 1 : 0);
        if (visible)
        {
            _ = await Assert.That(cut.Find("a").GetAttribute("href")).EndsWith("audit");
            _ = await Assert.That(cut.Find("a").TextContent).IsEqualTo("Audit log");
        }
    }

    [Test]
    public async Task Navigation_FollowsTheRoleOfTheCurrentState()
    {
        using var host = new AuditHost(RoleHost.AuthorClaim);
        var cut = host.Roles.Context.Render<AuditNav>();
        _ = await Assert.That(cut.FindAll("a")).IsEmpty();

        host.Roles.State.Replace("author-1", RoleHost.AdminClaim, raise: true);
        await cut.WaitForAssertionAsync(() => _ = cut.Find("a"));

        host.Roles.State.Replace("author-1", RoleHost.EditorClaim, raise: true);
        await cut.WaitForStateAsync(() => cut.FindAll("a").Count == 0);
    }

    [Test]
    public async Task Navigation_ThrowingAuthorizer_ShowsNoEntry()
    {
        using var host = new AuditHost(throwingAuthorizer: true);

        var cut = host.Roles.Context.Render<AuditNav>();

        _ = await Assert.That(cut.FindAll("a")).IsEmpty();
    }

    [Test]
    public async Task Layout_ContainsTheEntryForAdmin_AndNotForEditor()
    {
        using var admin = new AuditHost();
        using var editor = new AuditHost(RoleHost.EditorClaim);

        var forAdmin = Wrapped<AdminLayout>(admin);
        var forEditor = Wrapped<AdminLayout>(editor);

        _ = await Assert.That(forAdmin.Markup).Contains("Audit log");
        _ = await Assert.That(forEditor.Markup).DoesNotContain("Audit log");
    }

    private static bool PreviousDisabled(IRenderedComponent<AuditLogPage> cut) =>
        cut.FindAll("button").Single(b => b.TextContent == "Previous").HasAttribute("disabled");

    private static bool NextDisabled(IRenderedComponent<AuditLogPage> cut) =>
        cut.FindAll("button").Single(b => b.TextContent == "Next").HasAttribute("disabled");
}
