namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Settings;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Admin.Settings;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;
using NetEvolve.ForgeCMS.Tests.Unit.Settings;

public class SettingsPageTests
{
    private sealed class Builder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    private sealed class German : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public German() => CultureInfo.CurrentUICulture = new CultureInfo("de");

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static RoleHost Host(string? role = RoleHost.AdminClaim)
    {
        var host = new RoleHost(role);
        _ = new Builder(host.Context.Services).AddSiteSettings<SampleSettings>("sample");
        return host;
    }

    private static IRenderedComponent<SettingsPage> Render(RoleHost host, string? section = "sample") =>
        host.Context.Render<SettingsPage>(p => p.Add(c => c.Section, section));

    private static void Fill(IRenderedComponent<SettingsPage> cut, string id, string value) =>
        cut.Find($"#{id}").Change(value);

    private static string RenderAt(RoleHost host, string path)
    {
        host.Context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return host.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRoutes>()).Markup;
    }

    [Test]
    public async Task Admin_SeesTheFieldsOfTheSection()
    {
        using var host = Host();

        var cut = Render(host);

        _ = await Assert.That(cut.FindAll("input").Count).IsEqualTo(4);
        _ = await Assert.That(cut.Find("label[for='setting-Title']").TextContent).IsEqualTo("Site label");
    }

    [Test]
    public async Task InvalidInput_ShowsFieldMessages_AndStoresNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var host = Host();
        var cut = Render(host);

        Fill(cut, "setting-Title", "");
        Fill(cut, "setting-Count", "99");
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("#setting-Count-error").TextContent).Contains("between 1 and 10");
        _ = await Assert.That(cut.Find("#setting-Title").GetAttribute("aria-invalid")).IsEqualTo("true");
        _ = await Assert
            .That(await host.Context.Services.GetRequiredService<ISiteSettingsStore>().ReadAsync("sample", ct))
            .IsNull();
        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task ValidInput_IsSaved_AndConfirmed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var host = Host();
        var cut = Render(host);

        Fill(cut, "setting-Title", "Hello");
        Fill(cut, "setting-Count", "4");
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("[role='status']").TextContent).IsEqualTo("The settings were saved.");
        var typed = await host.Context.Services.GetRequiredService<ISiteSettings>().GetAsync<SampleSettings>(ct);
        _ = await Assert.That(typed.Title).IsEqualTo("Hello");
        _ = await Assert.That(typed.Count).IsEqualTo(4);
    }

    [Test]
    public async Task ValidInput_IsAudited_Once_WithTheSignedInActor(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var host = Host();
        var cut = Render(host);

        Fill(cut, "setting-Title", "Hello");
        await cut.Find("form").SubmitAsync();

        var audit = host.Context.Services.GetRequiredService<IAuditStore>();
        var entry = (await audit.ReadAsync(new AuditQuery(AuditQuery.MaxPageSize), ct)).Entries.Single();
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.Admin);
        _ = await Assert.That(entry.TargetType).IsEqualTo(AuditTargetType.Settings);
    }

    [Test]
    public async Task Overview_ListsTheRegisteredSections()
    {
        using var host = Host();

        var cut = Render(host, section: null);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task Form_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = Host();

        var cut = Render(host);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.ViewerClaim)]
    [Arguments(null)]
    public async Task OtherRoles_GetTheAnswerOfAnUnknownAddress(string? role)
    {
        using var known = Host(role);
        using var unknown = Host(role);

        var settings = RenderAt(known, "/settings/sample");
        var missing = RenderAt(unknown, "/no-such-admin-page");

        _ = await Assert.That(settings).IsEqualTo(missing);
        _ = await Assert.That(settings).Contains("Page not found");
    }

    [Test]
    public async Task UnknownSection_ShowsNotFound_AndNoForm()
    {
        using var host = Host();

        var cut = Render(host, "nope");

        _ = await Assert.That(cut.Markup).Contains("Page not found");
        _ = await Assert.That(cut.FindAll("form")).IsEmpty();
    }

    [Test]
    public async Task Checkbox_IsSaved_AsBoolean(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var host = Host();
        var cut = Render(host);

        Fill(cut, "setting-Title", "Hello");
        await cut.Find("#setting-Enabled")
            .ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });
        await cut.Find("form").SubmitAsync();

        var typed = await host.Context.Services.GetRequiredService<ISiteSettings>().GetAsync<SampleSettings>(ct);
        _ = await Assert.That(typed.Enabled).IsTrue();
    }

    [Test]
    public async Task SectionLevelMessage_IsShownAsAlert()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);
        _ = new Builder(host.Context.Services).AddSiteSettings<RuleSettings>("rule");
        var cut = Render(host, "rule");

        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Find("ul[role='alert']").TextContent).Contains("The section rule is broken.");
        _ = await Assert.That(cut.FindAll("[role='status']")).IsEmpty();
    }

    [Test]
    public async Task Overview_WithoutSections_SaysSo()
    {
        using var host = new RoleHost(RoleHost.AdminClaim);

        var cut = Render(host, section: null);

        _ = await Assert.That(cut.Markup).Contains("No settings sections are registered.");
    }

    [Test]
    public async Task Save_AfterTheRightIsLost_ShowsNotFound_AndStoresNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var host = Host();
        var cut = Render(host);
        Fill(cut, "setting-Title", "Hello");

        host.State.Replace("author-1", RoleHost.AuthorClaim, raise: false);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(cut.Markup).Contains("Page not found");
        _ = await Assert
            .That(await host.Context.Services.GetRequiredService<ISiteSettingsStore>().ReadAsync("sample", ct))
            .IsNull();
    }
}
