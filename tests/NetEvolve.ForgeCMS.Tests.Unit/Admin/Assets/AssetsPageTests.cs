namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class AssetsPageTests
{
    private static async Task<AssetInfo> Seed(
        AssetHost host,
        string path,
        string type = "image/png",
        byte[]? bytes = null
    ) =>
        await host.Roles.Assets.SaveAsync(
            new AssetPath(path),
            new MemoryStream(bytes ?? AssetHost.Png),
            type,
            null,
            default
        );

    private static IRenderedComponent<AssetsPage> Render(AssetHost host) => host.Roles.Context.Render<AssetsPage>();

    private static async Task Upload(IRenderedComponent<AssetsPage> cut, string name, byte[]? bytes = null)
    {
        var input = cut.Find("#upload-file");
        await cut.InvokeAsync(() =>
            cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(bytes ?? AssetHost.Png, name))
        );
        _ = input;
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.AdminClaim)]
    public async Task List_ShowsAllAssetsToEveryRole(string role)
    {
        using var host = new AssetHost(role);
        _ = await Seed(host, "media/a.png");
        _ = await Seed(host, "media/b.png");

        var cut = Render(host);

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(2);
        _ = await Assert.That(cut.Markup).Contains("media/a.png");
    }

    [Test]
    public async Task List_IsPaged()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        for (var i = 0; i < AssetsPage.PageSize + 5; i++)
        {
            _ = await Seed(host, $"media/f{i:000}.png");
        }

        var cut = Render(host);
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(AssetsPage.PageSize);

        var buttons = cut.FindAll("nav button");
        await buttons[^1].ClickAsync();

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(5);
    }

    [Test]
    public async Task Preview_OnlyImagesAsImg_AndNothingElseEmbedded()
    {
        using var host = new AssetHost(RoleHost.AdminClaim);
        _ = await Seed(host, "media/pic one.png");
        _ = await Seed(host, "media/doc.pdf", "application/pdf", System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n"));

        var cut = Render(host);

        var img = cut.FindAll("img");
        _ = await Assert.That(img.Count).IsEqualTo(1);
        _ = await Assert.That(img[0].GetAttribute("src")).IsEqualTo("/media/pic%20one.png");
        foreach (var tag in new[] { "object", "embed", "iframe", "audio", "video", "script" })
        {
            _ = await Assert.That(cut.FindAll(tag)).IsEmpty();
        }
    }

    [Test]
    public async Task Controls_Author_UploadButNoReplace_Admin_Replace()
    {
        using var author = new AssetHost(RoleHost.AuthorClaim);
        _ = await Seed(author, "media/a.png");
        using var editor = new AssetHost(RoleHost.EditorClaim);
        _ = await Seed(editor, "media/a.png");

        var a = Render(author);
        var e = Render(editor);

        _ = await Assert.That(a.FindAll("#upload-file").Count).IsEqualTo(1);
        _ = await Assert.That(a.FindAll("tbody input[type=file]")).IsEmpty();
        _ = await Assert.That(e.FindAll("tbody input[type=file]").Count).IsEqualTo(1);
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.AdminClaim)]
    public async Task NoDeleteActionIsRendered(string role)
    {
        using var host = new AssetHost(role);
        _ = await Seed(host, "media/a.png");

        var cut = Render(host);

        _ = await Assert.That(cut.Markup.Contains("delete", StringComparison.OrdinalIgnoreCase)).IsFalse();
        _ = await Assert.That(cut.Markup.Contains("löschen", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    [Test]
    public async Task NoMappedRole_ShowsNothingAndNoControls()
    {
        using var host = new AssetHost(RoleHost.ViewerClaim);
        _ = await Seed(host, "media/a.png");

        var cut = Render(host);

        _ = await Assert.That(cut.FindAll("tbody tr")).IsEmpty();
        _ = await Assert.That(cut.FindAll("input")).IsEmpty();
    }

    [Test]
    public async Task Upload_ShowsTheAssignedName()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        _ = await Seed(host, "media/photo.png");
        var cut = Render(host);

        await Upload(cut, "Photo.PNG");

        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("media/photo-2.png");
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(2);
    }

    [Test]
    public async Task Upload_Refused_ShowsLocalizedTextNotTheException_AndStoresNothing()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var cut = Render(host);

        await Upload(cut, "fake.png", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        var alert = cut.Find("[role=alert]").TextContent;
        _ = await Assert.That(alert).Contains("does not match");
        _ = await Assert.That(alert).DoesNotContain("Exception");
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_Refused_InGerman_ShowsGermanText()
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("de");
        try
        {
            using var host = new AssetHost(RoleHost.AuthorClaim);
            var cut = Render(host);

            await Upload(cut, "fake.png", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

            _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("stimmt nicht");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Test]
    public async Task Replace_ThroughThePage_ChangesTheVersion()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        var seed = await Seed(host, "media/a.png");
        var cut = Render(host);

        await cut.InvokeAsync(() =>
            cut.FindComponents<InputFile>()
                .Single(f =>
                    f.Instance.AdditionalAttributes!["id"]!.ToString()!.StartsWith("replace-", StringComparison.Ordinal)
                )
                .UploadFiles(InputFileContent.CreateFromBinary(AssetHost.Png, "whatever.png"))
        );

        var now = (await host.Roles.Assets.GetAsync(seed.Path, default))!.Info;
        _ = await Assert.That(now.Version != seed.Version).IsTrue();
        _ = await Assert.That(cut.Find("[role=status]").TextContent).Contains("media/a.png");
    }

    [Test]
    public async Task Controls_AreLabelled_AndKeyboardOperable()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        _ = await Seed(host, "media/a.png");

        var cut = Render(host);

        var inputs = cut.FindAll("input[type=file]");
        _ = await Assert.That(inputs.Count).IsEqualTo(2);
        foreach (var input in inputs)
        {
            var id = input.GetAttribute("id");
            _ = await Assert.That(cut.FindAll($"label[for='{id}']").Count).IsEqualTo(1);
            _ = await Assert.That(input.GetAttribute("tabindex")).IsNull();
        }

        foreach (var button in cut.FindAll("button"))
        {
            _ = await Assert.That(button.GetAttribute("type")).IsEqualTo("button");
        }

        _ = await Assert.That(cut.FindAll("img").All(i => i.GetAttribute("alt") is { Length: > 0 })).IsTrue();
        _ = await Assert.That(cut.Find("h1").GetAttribute("tabindex")).IsEqualTo("-1");
    }

    [Test]
    public async Task Nav_LinksToTheAssetsPage()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var cut = host.Roles.Context.Render<AssetsNav>();

        _ = await Assert.That(cut.Find("a").GetAttribute("href")).EndsWith("assets");
    }

    [Test]
    public async Task List_StoreFailure_ShowsAMessageNotTheException()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var faulty = new FaultyAssetStore(host.Roles.Assets)
        {
            OnList = new InvalidOperationException("secret detail"),
        };
        _ = host.Roles.Context.Services.AddSingleton<IAssetStore>(faulty);

        var cut = Render(host);

        var alert = cut.Find("[role=alert]").TextContent;
        _ = await Assert.That(alert).Contains("could not be loaded");
        _ = await Assert.That(cut.Markup).DoesNotContain("secret detail");
    }

    [Test]
    public async Task List_PreviousButton_GoesBackAPage()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        for (var i = 0; i < AssetsPage.PageSize + 5; i++)
        {
            _ = await Seed(host, $"media/f{i:000}.png");
        }

        var cut = Render(host);
        await cut.FindAll("nav button")[^1].ClickAsync();
        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(5);

        await cut.FindAll("nav button")[0].ClickAsync();

        _ = await Assert.That(cut.FindAll("tbody tr").Count).IsEqualTo(AssetsPage.PageSize);
    }

    [Test]
    public async Task Upload_MoreThanOneFile_IsRefusedAndStoresNothing()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var cut = Render(host);

        await cut.InvokeAsync(() =>
            cut.FindComponent<InputFile>()
                .UploadFiles(
                    InputFileContent.CreateFromBinary(AssetHost.Png, "a.png"),
                    InputFileContent.CreateFromBinary(AssetHost.Png, "b.png")
                )
        );

        _ = await Assert.That(cut.Find("[role=alert]").TextContent).Contains("exactly one file");
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task List_CancelledStore_IsNotShownAsAnAlert()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var faulty = new FaultyAssetStore(host.Roles.Assets) { OnList = new OperationCanceledException() };
        _ = host.Roles.Context.Services.AddSingleton<IAssetStore>(faulty);

        var cut = Render(host);

        _ = await Assert.That(cut.FindAll("[role=alert]")).IsEmpty();
    }
}
