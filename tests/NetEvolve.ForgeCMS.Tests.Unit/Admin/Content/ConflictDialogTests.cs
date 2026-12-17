namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using NetEvolve.ForgeCMS.Admin.Content;

public class ConflictDialogTests
{
    [Test]
    public async Task Overwrite_NeedsSecondConfirmation_ThenCallsBack()
    {
        using var host = new ContentTestHost();
        var overwritten = 0;
        var cut = host.Context.Render<ConflictDialog>(p => p.Add(c => c.OnOverwrite, () => overwritten++));

        await cut.FindAll("button").Single(b => b.TextContent == "Overwrite").ClickAsync();
        _ = await Assert.That(overwritten).IsEqualTo(0);
        _ = await Assert.That(cut.Markup).Contains("This cannot be undone");

        await cut.FindAll("button").Single(b => b.TextContent == "Yes, overwrite").ClickAsync();
        _ = await Assert.That(overwritten).IsEqualTo(1);
    }

    [Test]
    public async Task Back_ReturnsToFirstStep()
    {
        using var host = new ContentTestHost();
        var cut = host.Context.Render<ConflictDialog>();

        await cut.FindAll("button").Single(b => b.TextContent == "Overwrite").ClickAsync();
        await cut.FindAll("button").Single(b => b.TextContent == "Back").ClickAsync();

        _ = await Assert.That(cut.FindAll("button").Any(b => b.TextContent == "Reload")).IsTrue();
    }

    [Test]
    public async Task Reload_CallsBack_AndOverwriteCanBeHidden()
    {
        using var host = new ContentTestHost();
        var reloaded = 0;
        var cut = host.Context.Render<ConflictDialog>(p =>
            p.Add(c => c.OnReload, () => reloaded++).Add(c => c.AllowOverwrite, false)
        );

        await cut.FindAll("button").Single(b => b.TextContent == "Reload").ClickAsync();

        _ = await Assert.That(reloaded).IsEqualTo(1);
        _ = await Assert.That(cut.FindAll("button").Count).IsEqualTo(1);
        _ = await Assert.That(cut.Find("[role=alertdialog]")).IsNotNull();
    }
}
