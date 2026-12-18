namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Authorization;

using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Admin.Shell;
using Host = RevalidationHost;

/// <summary>The notice of an ended session and what a revoked circuit still lets the pages do.</summary>
public class SessionNoticeTests
{
    private static IRenderedComponent<AdminSessionGuard> RenderGuard(Host host) =>
        host.Context.Render<AdminSessionGuard>();

    [Test]
    public async Task Guard_RendersNothing_WhileTheSessionHolds()
    {
        using var host = new Host(Host.AdminClaim);

        var cut = RenderGuard(host);

        _ = await Assert.That(cut.FindAll("[role=alert]")).IsEmpty();
    }

    [Test]
    public async Task Guard_ShowsTheNoticeWithAFullLoadLink_AfterRevoke()
    {
        using var host = new Host(Host.AdminClaim);
        var cut = RenderGuard(host);
        var nav = host.Context.Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;

        await cut.InvokeAsync(() => host.Context.Services.GetRequiredService<AdminSessionState>().Revoke());

        var alert = cut.Find("[role=alert]");
        _ = await Assert.That(alert.TextContent).Contains("Copy");
        var link = alert.QuerySelector("a")!;
        // A target other than _self is not intercepted by the Blazor router: the click is a full page load.
        _ = await Assert.That(link.GetAttribute("target")).IsEqualTo("_top");
        _ = await Assert.That(link.GetAttribute("href")).IsEqualTo(nav.BaseUri);
        _ = await Assert.That(nav.Uri).IsEqualTo(before);
    }

    [Test]
    public async Task Guard_IsGerman_ForAGermanCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("de");
        try
        {
            using var host = new Host(Host.AdminClaim);
            var cut = RenderGuard(host);

            await cut.InvokeAsync(() => host.Context.Services.GetRequiredService<AdminSessionState>().Revoke());

            _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("kopieren");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Test]
    public async Task Revoke_KeepsTheTextOfTheEditorInTheDom_AndEveryHandlerIsRefused()
    {
        using var host = new Host(Host.AdminClaim);
        var guard = RenderGuard(host);
        var page = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        await page.Find("#title").InputAsync(new() { Value = "Unsaved title" });
        await page.Find("#slug").InputAsync(new() { Value = "unsaved" });

        await guard.InvokeAsync(() => host.Context.Services.GetRequiredService<AdminSessionState>().Revoke());
        foreach (var name in new[] { "SaveCoreAsync", "AskDelete", "DeleteAsync" })
        {
            var method = typeof(ContentEditPage).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            await page.InvokeAsync(async () =>
            {
                try
                {
                    if (method.Invoke(page.Instance, null) is Task task)
                    {
                        await task;
                    }
                }
                catch (NetEvolve.ForgeCMS.Abstractions.Authorization.PermissionDeniedException)
                {
                    // A refused command may surface as an exception; the store must stay untouched either way.
                }
            });
        }

        _ = await Assert.That(page.Find("#title").GetAttribute("value")).IsEqualTo("Unsaved title");
        _ = await Assert.That(guard.FindAll("[role=alert]").Count).IsEqualTo(1);
        _ = await Assert.That(await host.Store.GetAsync(new ContentPath("blog/unsaved.md"), default)).IsNull();
    }

    [Test]
    public async Task Layout_ShowsTheNotice_AndKeepsTheBodyInPlace(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        _ = host.Context.Services.AddCascadingAuthenticationState();
        var cut = host.Context.Render<Microsoft.AspNetCore.Components.Authorization.CascadingAuthenticationState>(p =>
            p.AddChildContent<AdminLayout>(l =>
                l.Add(
                    x => x.Body,
                    (RenderFragment)(b => b.AddMarkupContent(0, "<textarea id=\"draft\">Unsaved</textarea>"))
                )
            )
        );
        _ = await Assert.That(cut.FindAll("[role=alert]")).IsEmpty();

        await cut.InvokeAsync(() => host.Context.Services.GetRequiredService<AdminSessionState>().Revoke());

        _ = await Assert.That(cut.FindAll("[role=alert]").Count).IsEqualTo(1);
        _ = await Assert.That(cut.Find("#draft").TextContent).IsEqualTo("Unsaved");
    }
}
