namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class AssetPickerTests
{
    private sealed class Culture : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public Culture(string name) => CultureInfo.CurrentUICulture = new CultureInfo(name);

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private sealed class Probe
    {
        public List<(AssetInfo Asset, string Alt)> Picks { get; } = [];

        public int Cancels { get; set; }
    }

    private static readonly byte[] Pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n");

    private static async Task Seed(AssetHost host, string path, string type = "image/png", byte[]? bytes = null) =>
        _ = await host.Roles.Assets.SaveAsync(
            new AssetPath(path),
            new MemoryStream(bytes ?? AssetHost.Png),
            type,
            null,
            default
        );

    private static IRenderedComponent<AssetPicker> Render(AssetHost host, Probe probe) =>
        host.Roles.Context.Render<AssetPicker>(p =>
            p.Add(
                    c => c.OnPick,
                    (a, alt) =>
                    {
                        probe.Picks.Add((a, alt));
                        return Task.CompletedTask;
                    }
                )
                .Add(c => c.OnCancel, () => probe.Cancels++)
        );

    private static Task Alt(IRenderedComponent<AssetPicker> cut, string text) =>
        cut.Find("#asset-picker-alt").InputAsync(new ChangeEventArgs { Value = text });

    private static Task Upload(IRenderedComponent<AssetPicker> cut, string name, byte[]? bytes = null) =>
        cut.InvokeAsync(() =>
            cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(bytes ?? AssetHost.Png, name))
        );

    [Test]
    public async Task List_ShowsEveryAsset_AsRealButtons_WithAccessibleNames()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        await Seed(host, "media/a.png");
        await Seed(host, "media/doc.pdf", "application/pdf", Pdf);

        var cut = Render(host, new Probe());

        var buttons = cut.FindAll("li button");
        _ = await Assert.That(buttons.Count).IsEqualTo(2);
        _ = await Assert.That(buttons.All(b => b.GetAttribute("type") == "button")).IsTrue();
        _ = await Assert.That(buttons[0].TextContent).IsEqualTo("Insert media/a.png");
        _ = await Assert.That(buttons[1].TextContent).IsEqualTo("Insert media/doc.pdf");
    }

    [Test]
    public async Task List_IsPagedByTwenty()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        for (var i = 0; i < 25; i++)
        {
            await Seed(host, $"media/f{i:000}.png");
        }

        var cut = Render(host, new Probe());
        _ = await Assert.That(cut.FindAll("li button").Count).IsEqualTo(20);
        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 1 of 2");

        await cut.FindAll("nav button")[^1].ClickAsync();

        _ = await Assert.That(cut.FindAll("li button").Count).IsEqualTo(5);
        _ = await Assert.That(cut.Find("nav span").TextContent).IsEqualTo("Page 2 of 2");
    }

    [Test]
    public async Task EmptyStore_ShowsTheEmptyText()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var cut = Render(host, new Probe());

        _ = await Assert.That(cut.FindAll("li button")).IsEmpty();
        _ = await Assert.That(cut.Markup).Contains("No assets.");
    }

    [Test]
    public async Task Dialog_IsModal_Named_AndHasALabelledAltField()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var cut = Render(host, new Probe());

        var dialog = cut.Find("[role=alertdialog]");
        _ = await Assert.That(dialog.GetAttribute("aria-modal")).IsEqualTo("true");
        var title = cut.Find("#" + dialog.GetAttribute("aria-labelledby"));
        _ = await Assert.That(title.TextContent).IsEqualTo("Insert asset");
        var alt = cut.Find("#asset-picker-alt");
        _ = await Assert.That(cut.Find("label[for=asset-picker-alt]").TextContent).Contains("Alternative text");
        _ = await Assert.That(alt.GetAttribute("type")).IsEqualTo("text");
    }

    [Test]
    public async Task Focus_GoesToTheFirstControl()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var cut = Render(host, new Probe());

        var focused = host
            .Roles.Context.JSInterop.Invocations.Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
            .Select(i => ((ElementReference)i.Arguments[0]!).Id)
            .Last();
        _ = await Assert.That(cut.Find("#asset-picker-alt").GetAttribute("blazor:elementReference")).IsEqualTo(focused);
    }

    [Test]
    public async Task Image_WithoutAlt_IsNotInserted_AndAnAlertAsks()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        await Seed(host, "media/a.png");
        var probe = new Probe();
        var cut = Render(host, probe);

        await cut.Find("li button").ClickAsync();
        _ = await Assert.That(probe.Picks).IsEmpty();
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("alternative text");

        await Alt(cut, "   ");
        await cut.Find("li button").ClickAsync();
        _ = await Assert.That(probe.Picks).IsEmpty();

        await Alt(cut, "Logo");
        await cut.Find("li button").ClickAsync();
        _ = await Assert.That(probe.Picks).HasSingleItem();
        _ = await Assert.That(probe.Picks[0].Asset.Path.Value).IsEqualTo("media/a.png");
        _ = await Assert.That(probe.Picks[0].Alt).IsEqualTo("Logo");
    }

    [Test]
    public async Task Pdf_WithoutText_IsInserted()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        await Seed(host, "media/doc.pdf", "application/pdf", Pdf);
        var probe = new Probe();
        var cut = Render(host, probe);

        await cut.Find("li button").ClickAsync();

        _ = await Assert.That(probe.Picks).HasSingleItem();
        _ = await Assert.That(probe.Picks[0].Alt).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Escape_Cancels_AndInsertsNothing()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        await Seed(host, "media/a.png");
        var probe = new Probe();
        var cut = Render(host, probe);

        await cut.Find("[role=alertdialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        _ = await Assert.That(probe.Cancels).IsEqualTo(1);
        _ = await Assert.That(probe.Picks).IsEmpty();
    }

    [Test]
    public async Task CancelButton_Cancels()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var probe = new Probe();
        var cut = Render(host, probe);

        var cancel = cut.FindAll("button").Single(b => b.TextContent == "Cancel");
        await cancel.ClickAsync();

        _ = await Assert.That(probe.Cancels).IsEqualTo(1);
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.AdminClaim)]
    public async Task Upload_ForEveryRole_InsertsTheNewAsset(string role)
    {
        using var host = new AssetHost(role);
        var probe = new Probe();
        var cut = Render(host, probe);
        await Alt(cut, "Fresh");

        await Upload(cut, "Fresh Photo.png");

        _ = await Assert.That(probe.Picks).HasSingleItem();
        _ = await Assert.That(probe.Picks[0].Asset.Path.Value).IsEqualTo("media/fresh-photo.png");
        _ = await Assert.That(probe.Picks[0].Alt).IsEqualTo("Fresh");
        _ = await Assert.That(await host.StoredPathsAsync()).Contains("media/fresh-photo.png");
    }

    [Test]
    public async Task Upload_OfAnImage_WithoutAlt_StoresIt_ButInsertsNothingYet()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var probe = new Probe();
        var cut = Render(host, probe);

        await Upload(cut, "a.png");

        _ = await Assert.That(probe.Picks).IsEmpty();
        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("alternative text");
        _ = await Assert.That(cut.FindAll("li button").Count).IsEqualTo(1);
    }

    [Test]
    public async Task Upload_OfAPdf_WithoutText_InsertsIt()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var probe = new Probe();
        var cut = Render(host, probe);

        await Upload(cut, "doc.pdf", Pdf);

        _ = await Assert.That(probe.Picks).HasSingleItem();
        _ = await Assert.That(probe.Picks[0].Asset.ContentType).IsEqualTo("application/pdf");
    }

    [Test]
    public async Task Upload_Refused_ShowsALocalizedAlert_AndInsertsNothing()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var probe = new Probe();
        var cut = Render(host, probe);
        await Alt(cut, "Fake");

        await Upload(cut, "fake.png", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        var alert = cut.Find("[role=alert]").TextContent;
        _ = await Assert.That(alert).Contains("does not match");
        _ = await Assert.That(alert).DoesNotContain("Exception");
        _ = await Assert.That(probe.Picks).IsEmpty();
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_TooLarge_UsesTheSameLimitAsTheAssetsPage()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim, limit: 10);
        var probe = new Probe();
        var cut = Render(host, probe);
        await Alt(cut, "Big");

        await Upload(cut, "big.png");

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("larger than the allowed size");
        _ = await Assert.That(probe.Picks).IsEmpty();
    }

    [Test]
    public async Task Upload_IsHidden_WithoutTheRight()
    {
        using var host = new AssetHost(RoleHost.ViewerClaim);

        var cut = Render(host, new Probe());

        _ = await Assert.That(cut.FindAll("input[type=file]")).IsEmpty();
    }

    [Test]
    public async Task German_ShowsGermanTexts()
    {
        using var culture = new Culture("de");
        using var host = new AssetHost(RoleHost.AuthorClaim);
        await Seed(host, "media/a.png");

        var cut = Render(host, new Probe());

        _ = await Assert.That(cut.Find("[role=alertdialog] h2").TextContent).IsEqualTo("Asset einfügen");
        _ = await Assert.That(cut.Find("li button").TextContent).IsEqualTo("media/a.png einfügen");
        _ = await Assert.That(cut.Markup).Contains("Alternativtext");
        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent == "Abbrechen")).IsTrue();
    }
}
