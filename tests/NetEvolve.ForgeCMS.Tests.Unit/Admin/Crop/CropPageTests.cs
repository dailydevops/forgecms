namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Crop;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Admin.Crop;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class CropPageTests
{
    private static async Task<IRenderedComponent<CropPage>> OpenAsync(CropHost host, string placement)
    {
        _ = await host.SeedAsync();
        var cut = host.Render();
        await cut.Find("#crop-placement").ChangeAsync(new ChangeEventArgs { Value = placement });
        return cut;
    }

    private static Task KeyAsync(IRenderedComponent<CropPage> cut, string key, bool shift = false, bool ctrl = false) =>
        cut.Find("#crop-frame")
            .KeyDownAsync(
                new KeyboardEventArgs
                {
                    Key = key,
                    ShiftKey = shift,
                    CtrlKey = ctrl,
                }
            );

    private readonly record struct Box(string X, string Y, string Width, string Height);

    private static Box Fields(IRenderedComponent<CropPage> cut) =>
        new(
            cut.Find("#crop-x").GetAttribute("value")!,
            cut.Find("#crop-y").GetAttribute("value")!,
            cut.Find("#crop-width").GetAttribute("value")!,
            cut.Find("#crop-height").GetAttribute("value")!
        );

    private static Task FieldAsync(IRenderedComponent<CropPage> cut, string id, string value) =>
        cut.Find(id).ChangeAsync(new ChangeEventArgs { Value = value });

    [Test]
    public async Task Author_GetsTheAnswerOfAnUnknownPage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(RoleHost.AuthorClaim);
        _ = await host.SeedAsync();

        var cut = host.Render();

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Markup).Contains("Page not found");
            _ = await Assert.That(cut.FindAll("#crop-placement")).IsEmpty();
        }
    }

    [Test]
    public async Task Page_OffersEveryPlacement_AndNoEditorBeforeOneIsChosen(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        _ = await host.SeedAsync();

        var cut = host.Render();

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Find("h1").TextContent).IsEqualTo("Crop image");
            _ = await Assert
                .That(cut.Find("#crop-placement").QuerySelectorAll("option").Select(o => o.TextContent))
                .IsEquivalentTo(["Choose a placement", "hero (2:1)", "card (1:1)"]);
            _ = await Assert.That(cut.FindAll("#crop-frame")).IsEmpty();
            _ = await Assert.That(cut.Markup).Contains("400 x 300 pixels");
        }
    }

    [Test]
    public async Task ChoosingAPlacement_StartsWithTheLargestCenteredCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();

        var cut = await OpenAsync(host, "hero");

        using (Assert.Multiple())
        {
            _ = await Assert.That(Fields(cut)).IsEqualTo(new Box("0", "50", "400", "200"));
            _ = await Assert.That(cut.Find("#crop-preview").GetAttribute("viewBox")).IsEqualTo("0 50 400 200");
            _ = await Assert
                .That(cut.Find("#crop-frame").GetAttribute("aria-label"))
                .IsEqualTo("Crop area for placement hero");
            _ = await Assert.That(cut.Find("#crop-frame").GetAttribute("tabindex")).IsEqualTo("0");
            _ = await Assert.That(cut.Find("#crop-frame").GetAttribute("aria-describedby")).IsEqualTo("crop-help");
        }
    }

    [Test]
    public async Task ChoosingAPlacement_UsesItsSavedCrop_AndIgnoresOneThatNoLongerFits(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        host.Crops.Existing["hero"] = new CropRect(10, 20, 200, 100);
        host.Crops.Existing["card"] = new CropRect(0, 0, 900, 900);

        var cut = await OpenAsync(host, "hero");
        var hero = Fields(cut);
        await cut.Find("#crop-placement").ChangeAsync(new ChangeEventArgs { Value = "card" });
        var card = Fields(cut);
        await cut.Find("#crop-placement").ChangeAsync(new ChangeEventArgs { Value = "" });

        using (Assert.Multiple())
        {
            _ = await Assert.That(hero).IsEqualTo(new Box("10", "20", "200", "100"));
            _ = await Assert.That(card).IsEqualTo(new Box("50", "0", "300", "300"));
            _ = await Assert.That(cut.FindAll("#crop-frame")).IsEmpty();
        }
    }

    [Test]
    [Arguments(400, 300, 100, 50, 200, 100, "150", "50", "100", "100")]
    // Wider than the ratio by only 16 pixels: the section is 100x100, not the largest section of the image.
    [Arguments(400, 300, 0, 0, 116, 100, "8", "0", "100", "100")]
    public async Task ALegacyCropOfAnotherRatio_StartsWithTheGeneratedSection_AndSavesIt(
        int width,
        int height,
        int x,
        int y,
        int cropWidth,
        int cropHeight,
        string startX,
        string startY,
        string startWidth,
        string startHeight,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(width: width, height: height);
        host.Crops.Existing["card"] = new CropRect(x, y, cropWidth, cropHeight);

        var cut = await OpenAsync(host, "card");
        var start = Fields(cut);
        await KeyAsync(cut, "Enter");

        var expected = new Box(startX, startY, startWidth, startHeight);
        using (Assert.Multiple())
        {
            _ = await Assert.That(start).IsEqualTo(expected);
            _ = await Assert
                .That(host.Crops.Saved.Single().Crop)
                .IsEqualTo(
                    new CropRect(
                        int.Parse(startX, CultureInfo.InvariantCulture),
                        int.Parse(startY, CultureInfo.InvariantCulture),
                        int.Parse(startWidth, CultureInfo.InvariantCulture),
                        int.Parse(startHeight, CultureInfo.InvariantCulture)
                    )
                );
        }
    }

    [Test]
    public async Task Arrows_MoveTheCrop_AndStopAtTheEdges(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card"); // 300x300 at 50,0 in 400x300; one step is 4 pixels

        await KeyAsync(cut, "ArrowLeft");
        var left = Fields(cut);
        await KeyAsync(cut, "ArrowRight");
        await KeyAsync(cut, "ArrowRight");
        var right = Fields(cut);
        await KeyAsync(cut, "ArrowDown"); // already at the bottom edge
        var down = Fields(cut);
        await KeyAsync(cut, "ArrowUp"); // at the top edge: nothing moves
        var up = Fields(cut);

        using (Assert.Multiple())
        {
            _ = await Assert.That(left.X).IsEqualTo("46");
            _ = await Assert.That(right.X).IsEqualTo("54");
            _ = await Assert.That(down.Y).IsEqualTo("0");
            _ = await Assert.That(up.Y).IsEqualTo("0");
            _ = await Assert.That(up.Width).IsEqualTo("300");
        }
    }

    [Test]
    public async Task ShiftArrowsAndPlusMinus_ResizeAndKeepTheAspectRatio(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "hero"); // 400x200 at 0,50

        await KeyAsync(cut, "ArrowLeft", shift: true);
        var smaller = Fields(cut);
        await KeyAsync(cut, "-");
        var smallest = Fields(cut);
        await KeyAsync(cut, "ArrowUp", shift: true);
        await KeyAsync(cut, "+");
        var larger = Fields(cut);
        await KeyAsync(cut, "ArrowDown", shift: true);
        var down = Fields(cut);
        await KeyAsync(cut, "ArrowRight", shift: true);
        await KeyAsync(cut, "=");
        await KeyAsync(cut, "_");

        using (Assert.Multiple())
        {
            _ = await Assert.That(smaller).IsEqualTo(new Box("2", "51", "396", "198"));
            _ = await Assert.That(smallest.Width).IsEqualTo("392");
            _ = await Assert.That(smallest.Height).IsEqualTo("196");
            _ = await Assert.That(larger.Width).IsEqualTo("400");
            _ = await Assert.That(down.Width).IsEqualTo("396");
            _ = await Assert.That(Fields(cut).Width).IsEqualTo("396");
        }
    }

    [Test]
    public async Task Escape_ResetsTheCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        await KeyAsync(cut, "ArrowLeft");
        await KeyAsync(cut, "-", shift: false);

        await KeyAsync(cut, "Escape");

        _ = await Assert.That(Fields(cut)).IsEqualTo(new Box("50", "0", "300", "300"));
    }

    [Test]
    public async Task ResetButton_GoesBackToTheSavedCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        host.Crops.Existing["card"] = new CropRect(10, 10, 100, 100);
        var cut = await OpenAsync(host, "card");
        await KeyAsync(cut, "ArrowRight");

        await cut.Find("#crop-reset").ClickAsync();

        _ = await Assert.That(Fields(cut)).IsEqualTo(new Box("10", "10", "100", "100"));
    }

    [Test]
    public async Task Enter_SavesTheCropOfThePlacement(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        await KeyAsync(cut, "ArrowRight");

        await KeyAsync(cut, "Enter");

        using (Assert.Multiple())
        {
            _ = await Assert.That(host.Crops.Saved.Single().Placement).IsEqualTo("card");
            _ = await Assert.That(host.Crops.Saved.Single().Crop).IsEqualTo(new CropRect(54, 0, 300, 300));
            _ = await Assert.That(cut.Find("#crop-status").TextContent).Contains("The crop for card is saved");
            _ = await Assert.That(cut.FindAll("#crop-error")).IsEmpty();
        }
    }

    [Test]
    public async Task OtherKeys_ChangeNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");

        await KeyAsync(cut, "Tab");
        await KeyAsync(cut, "a");

        using (Assert.Multiple())
        {
            _ = await Assert.That(Fields(cut)).IsEqualTo(new Box("50", "0", "300", "300"));
            _ = await Assert.That(host.Crops.Saved).IsEmpty();
        }
    }

    [Test]
    public async Task Fields_WidthAndHeightKeepTheRatio_AndSaveSendsThem(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "hero");

        await FieldAsync(cut, "#crop-width", "200");
        var byWidth = Fields(cut);
        await FieldAsync(cut, "#crop-height", "80");
        var byHeight = Fields(cut);
        await FieldAsync(cut, "#crop-x", "10");
        await FieldAsync(cut, "#crop-y", "20");
        await cut.Find("#crop-form").SubmitAsync();

        using (Assert.Multiple())
        {
            _ = await Assert.That(byWidth).IsEqualTo(new Box("0", "50", "200", "100"));
            _ = await Assert.That(byHeight).IsEqualTo(new Box("0", "50", "160", "80"));
            _ = await Assert.That(host.Crops.Saved.Single().Crop).IsEqualTo(new CropRect(10, 20, 160, 80));
        }
    }

    [Test]
    [Arguments("#crop-x", "300", "The crop leaves the image")]
    [Arguments("#crop-y", "250", "The crop leaves the image")]
    [Arguments("#crop-width", "8", "The crop is too small")]
    [Arguments("#crop-width", "9999", "The crop leaves the image")]
    public async Task Fields_AnInvalidCrop_IsReportedAndNotSaved(
        string field,
        string value,
        string message,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "hero");

        await FieldAsync(cut, field, value);
        await cut.Find("#crop-form").SubmitAsync();

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Find("#crop-error").TextContent).Contains(message);
            _ = await Assert.That(cut.Find("#crop-error").GetAttribute("role")).IsEqualTo("alert");
            _ = await Assert.That(host.Crops.Saved).IsEmpty();
        }
    }

    [Test]
    [Arguments("abc")]
    [Arguments("-5")]
    [Arguments("")]
    [Arguments("1.5")]
    public async Task Fields_NotAWholeNumber_IsRefused(string value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "hero");

        await FieldAsync(cut, "#crop-x", value);

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Find("#crop-error").TextContent).Contains("Enter a whole number");
            _ = await Assert.That(Fields(cut).X).IsEqualTo("0");
        }
    }

    [Test]
    public async Task Keys_AfterAnInvalidField_RepairTheCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        await FieldAsync(cut, "#crop-x", "390");

        await KeyAsync(cut, "ArrowLeft");

        _ = await Assert.That(Fields(cut)).IsEqualTo(new Box("96", "0", "300", "300"));
    }

    [Test]
    public async Task Save_WhileAFieldHoldsNoNumber_IsRefusedUntilItIsFixed(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        await FieldAsync(cut, "#crop-x", "");

        await cut.Find("#crop-form").SubmitAsync();
        await KeyAsync(cut, "Enter");
        var refused = host.Crops.Saved.Count;
        var error = cut.Find("#crop-error").TextContent;
        await FieldAsync(cut, "#crop-x", "20");
        await cut.Find("#crop-form").SubmitAsync();

        using (Assert.Multiple())
        {
            _ = await Assert.That(refused).IsEqualTo(0);
            _ = await Assert.That(error).Contains("Enter a whole number");
            _ = await Assert.That(host.Crops.Saved.Single().Crop).IsEqualTo(new CropRect(20, 0, 300, 300));
        }
    }

    [Test]
    public async Task Save_AfterAResetOrAnotherPlacement_ForgetsTheBrokenField(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        await FieldAsync(cut, "#crop-x", "abc");
        await KeyAsync(cut, "Escape");
        await KeyAsync(cut, "Enter");
        await FieldAsync(cut, "#crop-x", "abc");
        await cut.Find("#crop-placement").ChangeAsync(new ChangeEventArgs { Value = "hero" });
        await KeyAsync(cut, "Enter");

        _ = await Assert.That(host.Crops.Saved.Select(s => s.Placement)).IsEquivalentTo(["card", "hero"]);
    }

    [Test]
    public async Task KeysWithCtrl_AreLeftToTheBrowser(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "hero");

        await KeyAsync(cut, "-", ctrl: true);
        await KeyAsync(cut, "Enter", ctrl: true);
        await cut.Find("#crop-frame").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowLeft", AltKey = true });
        await cut.Find("#crop-frame").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowLeft", MetaKey = true });

        using (Assert.Multiple())
        {
            _ = await Assert.That(Fields(cut)).IsEqualTo(new Box("0", "50", "400", "200"));
            _ = await Assert.That(host.Crops.Saved).IsEmpty();
        }
    }

    [Test]
    public async Task Save_WhenTheServiceFails_ShowsTheMessage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        host.Crops.Failure = new InvalidOperationException("secret detail");

        await KeyAsync(cut, "Enter");

        using (Assert.Multiple())
        {
            _ = await Assert
                .That(cut.Find("#crop-error").TextContent)
                .IsEqualTo("The crop could not be saved. Try again.");
            _ = await Assert.That(cut.Markup).DoesNotContain("secret detail");
        }
    }

    [Test]
    public async Task Save_AfterTheRightIsLost_ShowsTheAnswerOfAnUnknownPage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        var cut = await OpenAsync(host, "card");
        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: false);

        await cut.Find("#crop-form").SubmitAsync();

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Markup).Contains("Page not found");
            _ = await Assert.That(host.Crops.Saved).IsEmpty();
        }
    }

    [Test]
    [Arguments("media/missing.png", "The image was not found")]
    [Arguments(null, "The image was not found")]
    public async Task Page_ForAnImageThatDoesNotExist_ShowsAnError(
        string? path,
        string message,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();

        var cut = host.Render(path);

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Find("#crop-error").TextContent).Contains(message);
            _ = await Assert.That(cut.FindAll("#crop-placement")).IsEmpty();
        }
    }

    [Test]
    public async Task Page_WithoutPlacements_SaysSo(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost(placements: []);
        _ = await host.SeedAsync();

        var cut = host.Render();

        using (Assert.Multiple())
        {
            _ = await Assert.That(cut.Find("#crop-no-placements").TextContent).Contains("No image placements");
            _ = await Assert.That(cut.FindAll("#crop-placement")).IsEmpty();
        }
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim, 0)]
    [Arguments(RoleHost.EditorClaim, 1)]
    public async Task AssetsList_LinksToTheEditor_OnlyForImagesAndActorsWhoMayReplace(
        string role,
        int links,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new Assets.AssetHost(role);
        foreach (var (path, type) in new[] { ("media/a.png", "image/png"), ("media/b.pdf", "application/pdf") })
        {
            _ = await host.Roles.Assets.SaveAsync(
                new NetEvolve.ForgeCMS.Abstractions.Assets.AssetPath(path),
                new MemoryStream(Assets.AssetHost.Png),
                type,
                null,
                cancellationToken
            );
        }

        var cut = host.Roles.Context.Render<NetEvolve.ForgeCMS.Admin.Assets.AssetsPage>();

        var hrefs = cut.FindAll("a")
            .Select(a => a.GetAttribute("href"))
            .Where(h => h!.Contains("/assets/crop", StringComparison.Ordinal))
            .ToArray();
        _ = await Assert.That(hrefs.Length).IsEqualTo(links);
        _ = await Assert.That(hrefs.All(h => h == "http://localhost/assets/crop?path=media%2Fa.png")).IsTrue();
    }

    [Test]
    public async Task Page_Editor_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var host = new CropHost();
        host.Crops.Existing["hero"] = new CropRect(40, 30, 320, 160);
        var cut = await OpenAsync(host, "hero");

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task Page_Editor_InGerman_MatchesSnapshot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("de");
        try
        {
            using var host = new CropHost();
            var cut = await OpenAsync(host, "card");
            await KeyAsync(cut, "Enter");

            _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
