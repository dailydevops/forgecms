namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Admin.Content;

public class ContentEditPagePreviewOriginTests
{
    private sealed class OriginNavigationManager : NavigationManager
    {
        public OriginNavigationManager() =>
            Initialize("https://admin.example.test/", "https://admin.example.test/cms/");

        protected override void NavigateToCore(string uri, NavigationOptions options) { }

        protected override void SetNavigationLockState(bool value) { }
    }

    private static async Task<string> SrcdocAsync(string? address)
    {
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", body: "text");
        _ = host.Context.Services.RemoveAll<NavigationManager>();
        _ = host.Context.Services.AddSingleton<NavigationManager>(new OriginNavigationManager());
        _ = host.Context.Services.RemoveAll<IContentRouteIndex>();
        _ = host.Context.Services.AddSingleton(StubRouteIndex.Create(address, null));
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/a.md").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        return cut.Find("iframe").GetAttribute("srcdoc")!;
    }

    [Test]
    public async Task Preview_UsesTheOriginOfTheAdminRequest() =>
        _ = await Assert
            .That(await SrcdocAsync("/blog/a"))
            .IsEqualTo("<base href=\"https://admin.example.test/blog/a\">text");

    [Test]
    [Arguments("//evil.test/")]
    [Arguments("https://evil.test/")]
    public async Task Preview_ForeignAddress_GivesNoBaseWithAnotherOrigin(string address) =>
        _ = await Assert.That(await SrcdocAsync(address)).IsEqualTo("text");
}
