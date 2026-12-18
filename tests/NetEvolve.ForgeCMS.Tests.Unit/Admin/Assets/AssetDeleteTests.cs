namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class AssetDeleteTests
{
    private sealed class FakeUsage(AssetUsageResult? result, Exception? failure = null) : IAssetUsage
    {
        public int Calls { get; private set; }

        public ValueTask<AssetUsageResult> FindAsync(AssetPath asset, int limit, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls += 1;
            return failure is null ? ValueTask.FromResult(result!) : throw failure;
        }
    }

    private static AssetUsageResult Usage(AssetUsageStatus status, bool more = false, params string[] users) =>
        new([.. users.Select(u => new ContentPath(u))], more, status);

    private static void UseUsage(AssetHost host, IAssetUsage? usage)
    {
        _ = host.Roles.Context.Services.RemoveAll<IAssetUsage>();
        if (usage is not null)
        {
            _ = host.Roles.Context.Services.AddSingleton(usage);
        }
    }

    private static async Task<AssetInfo> Seed(AssetHost host, string path = "media/a.png") =>
        await host.Roles.Assets.SaveAsync(
            new AssetPath(path),
            new MemoryStream(AssetHost.Png),
            "image/png",
            null,
            default
        );

    private static IRenderedComponent<AssetsPage> Render(AssetHost host) => host.Roles.Context.Render<AssetsPage>();

    private static IElement Button(IRenderedComponent<AssetsPage> cut, string startsWith) =>
        cut.FindAll("button").First(b => b.TextContent.StartsWith(startsWith, StringComparison.Ordinal));

    private static async Task<IRenderedComponent<AssetsPage>> OpenAsync(AssetHost host)
    {
        var cut = Render(host);
        await Button(cut, "Delete media/a.png").ClickAsync();
        return cut;
    }

    private static async Task<bool> ExistsAsync(AssetHost host, string path = "media/a.png") =>
        await host.Roles.Assets.GetAsync(new AssetPath(path), default) is not null;

    [Test]
    [Arguments(RoleHost.AuthorClaim, false)]
    [Arguments(RoleHost.EditorClaim, false)]
    [Arguments(RoleHost.AdminClaim, true)]
    public async Task Role_Matrix_Control_And_Action(string role, bool allowed)
    {
        using var host = new AssetHost(role);
        var seed = await Seed(host);
        var cut = Render(host);
        var (actions, scope) = host.Actions();
        using var scopeLease = scope;

        var result = await actions.DeleteAsync(seed, default);

        _ = await Assert.That(cut.FindAll("tbody button").Count).IsEqualTo(allowed ? 1 : 0);
        _ = await Assert.That(result.IsSuccess).IsEqualTo(allowed);
        _ = await Assert.That(result.ErrorKey).IsEqualTo(allowed ? null : "NotPermitted");
        _ = await Assert.That(await ExistsAsync(host)).IsEqualTo(!allowed);
    }

    [Test]
    public async Task Action_CoreRefusal_IsMapped_WhenTheActionCheckPasses()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        var seed = await Seed(host);
        _ = host.Roles.Context.Services.AddScoped<ICmsAuthorizer>(_ => new AllowOnceAuthorizer());
        var (actions, scope) = host.Actions();
        using var scopeLease = scope;

        var result = await actions.DeleteAsync(seed, default);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("NotPermitted");
        _ = await Assert.That(await ExistsAsync(host)).IsTrue();
    }

    private sealed class AllowOnceAuthorizer : ICmsAuthorizer
    {
        private int _calls;

        public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
            ValueTask.FromResult(_calls++ == 0);
    }

    [Test]
    public async Task NoActor_CannotDelete()
    {
        using var host = new AssetHost(null);
        var (actions, scope) = host.Actions();
        using var scopeLease = scope;

        _ = await Assert.That(await actions.ReadCanDeleteAsync(default)).IsFalse();
    }

    [Test]
    public async Task Dialog_Unused_SaysNotUsed_AndIsAccessible()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current)));

        var cut = await OpenAsync(host);

        var dialog = cut.Find("[role=alertdialog]");
        _ = await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        _ = await Assert.That(cut.Find("#asset-delete-title").TextContent).Contains("Delete this asset");
        var text = cut.Find("#asset-delete-text").TextContent;
        _ = await Assert.That(text).Contains("No content uses this asset");
        _ = await Assert.That(text).DoesNotContain("not known");
        _ = await Assert.That(text).Contains("raw HTML, front matter and directives");
        _ = await Assert.That(dialog.GetAttribute("aria-labelledby")).IsEqualTo("asset-delete-title");
        _ = await Assert.That(dialog.GetAttribute("aria-describedby")).IsEqualTo("asset-delete-text");
    }

    [Test]
    public async Task Dialog_Used_ListsPaths_WithoutUnknownWarning()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current, false, "blog/a.md", "blog/b.md")));

        var cut = await OpenAsync(host);

        var text = cut.Find("#asset-delete-text").TextContent;
        _ = await Assert
            .That(cut.FindAll("#asset-delete-text li").Select(l => l.TextContent))
            .IsEquivalentTo(["blog/a.md", "blog/b.md"]);
        _ = await Assert.That(text).DoesNotContain("No content uses");
        _ = await Assert.That(text).DoesNotContain("not known");
        _ = await Assert.That(text).DoesNotContain("and more");
    }

    [Test]
    public async Task Dialog_HasMore_SaysAndMore()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current, true, "blog/a.md")));

        var cut = await OpenAsync(host);

        _ = await Assert.That(cut.Find("#asset-delete-text").TextContent).Contains("and more content items");
    }

    [Test]
    public async Task Dialog_ShowsAtMostMaxLimitPaths()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        var many = Enumerable.Range(0, IAssetUsage.MaxLimit + 20).Select(i => $"blog/p{i:000}.md").ToArray();
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current, true, many)));

        var cut = await OpenAsync(host);

        _ = await Assert.That(cut.FindAll("#asset-delete-text li").Count).IsEqualTo(IAssetUsage.MaxLimit);
    }

    [Test]
    [Arguments(AssetUsageStatus.Stale)]
    [Arguments(AssetUsageStatus.Incomplete)]
    [Arguments(AssetUsageStatus.NotReady)]
    public async Task Dialog_NotCurrent_IsNeverShownAsUnused_AndNeedsConfirmation(AssetUsageStatus status)
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(status)));

        var cut = await OpenAsync(host);

        var text = cut.Find("#asset-delete-text").TextContent;
        _ = await Assert.That(text).Contains("not known which content uses");
        _ = await Assert.That(text).DoesNotContain("No content uses");
        _ = await Assert.That(text).Contains("raw HTML, front matter and directives");
        _ = await Assert.That(await ExistsAsync(host)).IsTrue();
    }

    [Test]
    public async Task Dialog_NotCurrentWithUsers_ListsThemAndWarns()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Stale, false, "blog/a.md")));

        var cut = await OpenAsync(host);

        _ = await Assert.That(cut.FindAll("#asset-delete-text li").Count).IsEqualTo(1);
        _ = await Assert.That(cut.Find("#asset-delete-text").TextContent).Contains("not known which content uses");
    }

    [Test]
    public async Task Dialog_NoUsageRegistered_SaysUnknown()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, null);

        var cut = await OpenAsync(host);

        var text = cut.Find("#asset-delete-text").TextContent;
        _ = await Assert.That(text).Contains("not known which content uses");
        _ = await Assert.That(text).DoesNotContain("No content uses");
    }

    [Test]
    public async Task Dialog_UsageFails_SaysUnknown_NotTheException()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(null, new InvalidOperationException("secret detail")));

        var cut = await OpenAsync(host);

        _ = await Assert.That(cut.Find("#asset-delete-text").TextContent).Contains("not known which content uses");
        _ = await Assert.That(cut.Markup).DoesNotContain("secret detail");
    }

    [Test]
    public async Task Usage_Cancelled_Propagates()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        UseUsage(host, new FakeUsage(null, new OperationCanceledException()));
        var (actions, scope) = host.Actions();
        using var scopeLease = scope;

        _ = await Assert
            .That(async () => await actions.FindUsageAsync(new AssetPath("media/a.png"), default))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Dialog_HostilePathText_StaysEncoded()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        const string Hostile = "blog/<img src=x onerror=alert(1)>.md";
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current, false, Hostile)));

        var cut = await OpenAsync(host);

        _ = await Assert.That(cut.FindAll("#asset-delete-text img")).IsEmpty();
        _ = await Assert.That(cut.Find("#asset-delete-text li").TextContent).IsEqualTo(Hostile);
        _ = await Assert.That(cut.Markup).Contains("&lt;img src=x onerror=alert(1)&gt;");
    }

    [Test]
    public async Task Dialog_CancelButtonIsFirst_AndGetsFocus_DestructiveIsNotDefault()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current)));

        var cut = await OpenAsync(host);

        var buttons = cut.FindAll("[role=alertdialog] button");
        _ = await Assert.That(buttons[0].TextContent).IsEqualTo("Cancel");
        _ = await Assert.That(buttons.All(b => b.GetAttribute("type") == "button")).IsTrue();
        var focused = host
            .Roles.Context.JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((Microsoft.AspNetCore.Components.ElementReference)i.Arguments[0]!).Id)
            .Last();
        _ = await Assert.That(buttons[0].GetAttribute("blazor:elementReference")).IsEqualTo(focused);
    }

    [Test]
    public async Task Confirm_DeletesWithTheListedVersion()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Current)));
        var cut = await OpenAsync(host);

        await Button(cut, "Delete permanently").ClickAsync();

        _ = await Assert.That(await ExistsAsync(host)).IsFalse();
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("Deleted media/a.png");
        _ = await Assert.That(cut.FindAll("tbody tr")).IsEmpty();
    }

    [Test]
    public async Task Cancel_DeletesNothing_AndClosesTheDialog()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        var cut = await OpenAsync(host);

        await Button(cut, "Cancel").ClickAsync();

        _ = await Assert.That(await ExistsAsync(host)).IsTrue();
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
    }

    [Test]
    public async Task Escape_Cancels()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        var cut = await OpenAsync(host);

        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(await ExistsAsync(host)).IsTrue();
        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
    }

    [Test]
    public async Task Confirm_StaleVersion_ShowsConflict_AndKeepsTheAsset()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        var seed = await Seed(host);
        var cut = await OpenAsync(host);
        _ = await host.Roles.Assets.SaveAsync(
            seed.Path,
            new MemoryStream([.. AssetHost.Png, 0]),
            "image/png",
            seed.Version,
            default
        );

        await Button(cut, "Delete permanently").ClickAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("changed in the meantime");
        _ = await Assert.That(await ExistsAsync(host)).IsTrue();
    }

    [Test]
    public async Task Confirm_MissingAsset_ShowsNotFound()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        var seed = await Seed(host);
        var cut = await OpenAsync(host);
        await host.Roles.Assets.DeleteAsync(seed.Path, seed.Version, default);

        await Button(cut, "Delete permanently").ClickAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("no longer exists");
    }

    [Test]
    public async Task Confirm_StoreFailure_ShowsLocalizedTextNotTheException()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        _ = host.Roles.Context.Services.AddSingleton<IAssetStore>(
            new ThrowingDeleteStore(host.Roles.Assets, new InvalidOperationException("secret detail"))
        );
        var cut = await OpenAsync(host);

        await Button(cut, "Delete permanently").ClickAsync();

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("could not be deleted");
        _ = await Assert.That(cut.Markup).DoesNotContain("secret detail");
    }

    [Test]
    public async Task Handlers_DoNothingWhileTheDialogIsClosed()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host);
        var cut = Render(host);

        await cut.InvokeAsync(() => cut.Instance.ConfirmDeleteAsync());
        cut.Instance.CancelDelete();

        _ = await Assert.That(await ExistsAsync(host)).IsTrue();
        _ = await Assert.That(cut.FindAll("[role=alert]")).IsEmpty();
    }

    [Test]
    public async Task OpenHandler_DoesNothingForNonAdmin_AndWhileOpen()
    {
        using var editor = new AssetHost(RoleHost.EditorClaim);
        var seed = await Seed(editor);
        var usage = new FakeUsage(Usage(AssetUsageStatus.Current));
        UseUsage(editor, usage);
        var cut = Render(editor);

        await cut.InvokeAsync(() => cut.Instance.OpenDeleteAsync(seed));

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(usage.Calls).IsEqualTo(0);

        using var admin = new AssetHost(RoleHost.AdminClaim);
        var item = await Seed(admin);
        var adminUsage = new FakeUsage(Usage(AssetUsageStatus.Current));
        UseUsage(admin, adminUsage);
        var cut2 = Render(admin);
        await cut2.InvokeAsync(() => cut2.Instance.OpenDeleteAsync(item));
        await cut2.InvokeAsync(() => cut2.Instance.OpenDeleteAsync(item));

        _ = await Assert.That(adminUsage.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task Dialog_InGerman_ShowsGermanTexts()
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("de");
        try
        {
            using var host = new AssetHost(RoleHost.AdminClaim);
            _ = await Seed(host);
            UseUsage(host, new FakeUsage(Usage(AssetUsageStatus.Stale, true, "blog/a.md")));
            var cut = Render(host);
            await Button(cut, "media/a.png löschen").ClickAsync();

            _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private sealed class ThrowingDeleteStore(IAssetStore inner, Exception failure) : IAssetStore
    {
        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => inner.GetAsync(path, ct);

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
            inner.ListAsync(query, ct);

        public ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        ) => inner.SaveAsync(path, content, contentType, expectedVersion, ct);

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
            throw failure;
    }
}
