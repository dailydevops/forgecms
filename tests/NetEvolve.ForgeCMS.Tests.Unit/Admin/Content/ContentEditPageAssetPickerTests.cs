namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The "Insert asset" button of the content editor: when it shows, the dialog, and how the reference reaches the body.</summary>
public class ContentEditPageAssetPickerTests
{
    private const string Me = "author-1";
    private const string Insert = "forgeCmsEditor.insertAtCursor";
    private const string Markdown = "![Logo](/media/my%20pic.png)";

    private static RoleHost NewHost(string role = RoleHost.AuthorClaim)
    {
        var host = new RoleHost(role, Me);
        _ = Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddScoped<AssetActions>(
            host.Context.Services
        );
        return host;
    }

    private static IRenderedComponent<ContentEditPage> Edit(RoleHost host, string? path = null) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, path).Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static async Task SeedPic(RoleHost host) =>
        _ = await host.Assets.SaveAsync(
            new AssetPath("media/my pic.png"),
            new MemoryStream(Assets.AssetHost.Png),
            "image/png",
            null,
            default
        );

    private static async Task PickPic(IRenderedComponent<ContentEditPage> cut)
    {
        await cut.Find("#insert-asset").ClickAsync();
        await cut.Find("#asset-picker-alt").InputAsync(new ChangeEventArgs { Value = "Logo" });
        await cut.Find("li button").ClickAsync();
    }

    [Test]
    public async Task Button_IsShown_BesideTheBodyLabel_OutsideTheEditorHost()
    {
        using var host = NewHost();

        var cut = Edit(host);

        var button = cut.Find("#insert-asset");
        _ = await Assert.That(button.GetAttribute("type")).IsEqualTo("button");
        _ = await Assert.That(button.TextContent).IsEqualTo("Insert asset");
        _ = await Assert.That(button.Closest("[data-forge-editor]")).IsNull();
        _ = await Assert.That(cut.Find("label[for=body]").NextElementSibling!.Id).IsEqualTo("insert-asset");
    }

    [Test]
    public async Task Button_IsAbsent_WithoutAnAssetStore()
    {
        using var host = new ContentTestHost();

        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        _ = await Assert.That(cut.FindAll("#insert-asset")).IsEmpty();
    }

    [Test]
    public async Task Button_IsAbsent_WhenTheItemIsReadOnly()
    {
        using var host = NewHost();
        _ = await host.SeedAsync("foreign", "someone-else");

        var cut = Edit(host, "blog/foreign.md");

        _ = await Assert.That(cut.Find("#body").HasAttribute("disabled")).IsTrue();
        _ = await Assert.That(cut.FindAll("#insert-asset")).IsEmpty();
    }

    [Test]
    public async Task Opening_ShowsThePicker_AndMakesTheFormInert()
    {
        using var host = NewHost();
        var cut = Edit(host);

        await cut.Find("#insert-asset").ClickAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).HasSingleItem();
        _ = await Assert.That(cut.Find("form").Closest("[inert]")).IsNotNull();
    }

    [Test]
    public async Task Pick_ClosesTheDialog_AndInsertsAtTheCursor()
    {
        using var host = NewHost();
        await SeedPic(host);
        _ = host.Context.JSInterop.Setup<bool>(Insert, Markdown).SetResult(true);
        var cut = Edit(host);

        await PickPic(cut);

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(cut.Find("form").Closest("[inert]")).IsNull();
        _ = await Assert.That(host.Context.JSInterop.Invocations.Count(i => i.Identifier == Insert)).IsEqualTo(1);
        // The editor wrote into the text; the page did not touch the textarea itself.
        _ = await Assert.That(cut.Find("#body").TextContent).IsEmpty();
    }

    [Test]
    public async Task Pick_WhenTheEditorIsNotThere_AppendsToTheEnd_AndRefreshesThePreview()
    {
        using var host = NewHost();
        await SeedPic(host);
        _ = host.Context.JSInterop.Setup<bool>(Insert, Markdown).SetResult(false);
        _ = await host.SeedAsync("mine", Me);
        var cut = Edit(host, "blog/mine.md");

        await PickPic(cut);

        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo("Body\n\n" + Markdown);
        _ = await Assert.That(cut.Find("iframe").GetAttribute("srcdoc")).Contains(Markdown);
    }

    [Test]
    public async Task Pick_WhenTheScriptThrows_AppendsToTheEnd()
    {
        using var host = NewHost();
        await SeedPic(host);
        _ = host.Context.JSInterop.Setup<bool>(Insert, Markdown).SetException(new JSException("not loaded"));
        var cut = Edit(host);

        await PickPic(cut);

        _ = await Assert.That(cut.Find("#body").TextContent).IsEqualTo(Markdown);
        _ = await Assert.That(cut.Find("iframe").GetAttribute("srcdoc")).Contains(Markdown);
    }

    [Test]
    public async Task Cancel_InsertsNothing_AndClosesTheDialog()
    {
        using var host = NewHost();
        await SeedPic(host);
        var cut = Edit(host);
        await cut.Find("#insert-asset").ClickAsync();

        await cut.FindAll("[role=alertdialog] button").Single(b => b.TextContent == "Cancel").ClickAsync();

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(host.Context.JSInterop.Invocations.Any(i => i.Identifier == Insert)).IsFalse();
        _ = await Assert.That(cut.Find("#body").TextContent).IsEmpty();
    }

    [Test]
    public async Task Escape_Cancels()
    {
        using var host = NewHost();
        var cut = Edit(host);
        await cut.Find("#insert-asset").ClickAsync();

        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(cut.FindAll("[role=alertdialog]")).IsEmpty();
        _ = await Assert.That(host.Context.JSInterop.Invocations.Any(i => i.Identifier == Insert)).IsFalse();
    }
}
