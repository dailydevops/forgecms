namespace NetEvolve.ForgeCMS.Tests.Unit.Admin;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Admin.Shell;

public class AdminHomeTests
{
    [Test]
    public async Task Render_ShowsWelcomeHeading()
    {
        using var context = new BunitContext();
        _ = context.Services.AddLocalization();

        var cut = context.Render<AdminHome>();

        _ = await Assert.That(cut.Find("h1").TextContent).IsEqualTo("Welcome to the ForgeCMS admin.");
    }
}
