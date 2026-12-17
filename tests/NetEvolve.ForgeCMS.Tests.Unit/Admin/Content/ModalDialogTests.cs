namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Admin.Shell;

public class ModalDialogTests
{
    private static IRenderedComponent<ContentEditPage> RenderEdit(ContentTestHost host) =>
        host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

    private static IElement Button(IRenderedComponent<ContentEditPage> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent == text);

    private static string? LastFocusedId(ContentTestHost host) =>
        host
            .Context.JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((ElementReference)i.Arguments[0]!).Id)
            .LastOrDefault();

    private static string? RefId(IElement element) => element.GetAttribute("blazor:elementReference");

    private static bool Inert(IRenderedComponent<ContentEditPage> cut) =>
        cut.Find("form").ParentElement!.HasAttribute("inert");

    // The reference id is only present on the first render of an element, so read it before any later diff.
    private static async Task<(IRenderedComponent<ContentEditPage> Cut, string? DeleteId)> OpenDeleteAsync(
        ContentTestHost host
    )
    {
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        var id = RefId(Button(cut, "Delete"));
        await Button(cut, "Delete").ClickAsync();
        return (cut, id);
    }

    [Test]
    public async Task DeleteDialog_IsModal_LabelledDescribed_AndBackgroundInert()
    {
        using var host = new ContentTestHost();
        var (cut, deleteId) = await OpenDeleteAsync(host);

        var dialog = cut.Find("[role=alertdialog]");
        _ = await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        _ = await Assert.That(dialog.GetAttribute("aria-labelledby")).IsEqualTo("delete-text");
        _ = await Assert.That(dialog.GetAttribute("aria-describedby")).IsEqualTo("delete-text");
        _ = await Assert.That(dialog.Closest("[inert]")).IsNull();
        _ = await Assert.That(Inert(cut)).IsTrue();
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(RefId(Button(cut, "Cancel")));
    }

    [Test]
    public async Task DeleteDialog_Cancel_RestoresFocusToDeleteButton_AndRemovesInert()
    {
        using var host = new ContentTestHost();
        var (cut, deleteId) = await OpenDeleteAsync(host);

        await Button(cut, "Cancel").ClickAsync();

        _ = await Assert.That(Inert(cut)).IsFalse();
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(deleteId);
    }

    [Test]
    public async Task DeleteDialog_Escape_Cancels_AndOtherKeysDoNot()
    {
        using var host = new ContentTestHost();
        var (cut, deleteId) = await OpenDeleteAsync(host);

        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(1);

        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(deleteId);
    }

    [Test]
    public async Task DiscardDialog_IsModal_Inert_AndStayFocusesHeading()
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        var headingId = RefId(cut.Find("h1"));
        await cut.Find("#title").InputAsync(new ChangeEventArgs { Value = "Changed" });
        host.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("/elsewhere");

        var dialog = cut.Find("[role=alertdialog]");
        _ = await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        _ = await Assert.That(dialog.GetAttribute("aria-labelledby")).IsEqualTo("discard-text");
        _ = await Assert.That(dialog.GetAttribute("aria-describedby")).IsEqualTo("discard-text");
        _ = await Assert.That(Inert(cut)).IsTrue();

        await dialog.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(0);
        _ = await Assert.That(Inert(cut)).IsFalse();
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(headingId);
    }

    private static async Task<(IRenderedComponent<ContentEditPage> Cut, string? SaveId)> ConflictAsync(
        ContentTestHost host
    )
    {
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        var saveId = RefId(Button(cut, "Save"));
        _ = await host.Store.SaveAsync(seeded with { Title = "Theirs" }, seeded.Version, default);
        await cut.Find("#title").InputAsync(new ChangeEventArgs { Value = "Mine" });
        await cut.Find("form").SubmitAsync();
        return (cut, saveId);
    }

    [Test]
    public async Task ConflictDialog_IsModal_Inert_AndReloadReturnsFocusToSave()
    {
        using var host = new ContentTestHost();
        var (cut, saveId) = await ConflictAsync(host);

        var dialog = cut.Find("[role=alertdialog]");
        _ = await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        _ = await Assert.That(dialog.GetAttribute("aria-labelledby")).IsEqualTo("conflict-title");
        _ = await Assert.That(dialog.GetAttribute("aria-describedby")).IsEqualTo("conflict-text");
        _ = await Assert.That(Inert(cut)).IsTrue();

        await Button(cut, "Reload").ClickAsync();

        _ = await Assert.That(Inert(cut)).IsFalse();
        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(saveId);
    }

    [Test]
    public async Task ConflictDialog_Escape_OnlyLeavesTheOverwriteConfirmation()
    {
        using var host = new ContentTestHost();
        var (cut, _) = await ConflictAsync(host);

        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        _ = await Assert.That(cut.FindAll("[role=alertdialog]").Count).IsEqualTo(1);
        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("Reload");

        await Button(cut, "Overwrite").ClickAsync();
        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(cut.Find("[role=alertdialog]").TextContent).Contains("Reload");
    }

    [Test]
    public async Task ConflictFromDelete_Reload_ReturnsFocusToDelete()
    {
        using var host = new ContentTestHost();
        var seeded = await host.SeedAsync("a", "Alpha");
        var cut = RenderEdit(host);
        var deleteId = RefId(Button(cut, "Delete"));
        _ = await host.Store.SaveAsync(seeded with { Title = "Theirs" }, seeded.Version, default);
        await Button(cut, "Delete").ClickAsync();
        await Button(cut, "Delete now").ClickAsync();

        await Button(cut, "Reload").ClickAsync();

        _ = await Assert.That(LastFocusedId(host)).IsEqualTo(deleteId);
    }

    [Test]
    public async Task Layout_HeaderIsInertWhileDialogOpen()
    {
        using var host = new ContentTestHost();
        _ = host.Context.AddAuthorization();
        _ = await host.SeedAsync("a", "Alpha");
        var cut = host.Context.Render<AdminLayout>(p =>
            p.Add(
                c => c.Body,
                b =>
                {
                    b.OpenComponent<ContentEditPage>(0);
                    b.AddAttribute(1, nameof(ContentEditPage.Collection), "blog");
                    b.AddAttribute(2, nameof(ContentEditPage.Path), "blog/a.md");
                    b.CloseComponent();
                }
            )
        );
        _ = await Assert.That(cut.Find("header").HasAttribute("inert")).IsFalse();

        await cut.FindAll("button").Single(b => b.TextContent == "Delete").ClickAsync();
        _ = await Assert.That(cut.Find("header").HasAttribute("inert")).IsTrue();

        await cut.FindAll("button").Single(b => b.TextContent == "Cancel").ClickAsync();
        _ = await Assert.That(cut.Find("header").HasAttribute("inert")).IsFalse();
        cut.Dispose();
    }
}
