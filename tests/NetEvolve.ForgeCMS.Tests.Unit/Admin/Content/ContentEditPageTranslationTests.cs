namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Translation;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

public class ContentEditPageTranslationTests
{
    private const string Link = "a[href*='translate']";

    private static IRenderedComponent<ContentEditPage> Render(ContentTestHost host, string? path) =>
        host.Context.Render<ContentEditPage>(p => p.Add(c => c.Collection, "blog").Add(c => c.Path, path));

    private static ContentTestHost Host(bool provider = true, ICmsAuthorizer? authorizer = null)
    {
        var host = new ContentTestHost();
        if (provider)
        {
            _ = host.Context.Services.AddSingleton<ITranslationProvider>(new FakeTranslationProvider());
        }

        if (authorizer is not null)
        {
            _ = host.Context.Services.AddSingleton(authorizer);
        }

        return host;
    }

    [Test]
    public async Task Edit_LinksToTheTranslationPage_WithTheEscapedPath()
    {
        using var host = Host();
        _ = await host.SeedAsync("a", "A");

        var cut = Render(host, "blog/a.md");

        _ = await Assert
            .That(cut.Find(Link).GetAttribute("href"))
            .IsEqualTo("http://localhost/translate?path=blog%2Fa.md");
    }

    [Test]
    public async Task Edit_WithoutProvider_HasNoLink()
    {
        using var host = Host(provider: false);
        _ = await host.SeedAsync("a", "A");

        _ = await Assert.That(Render(host, "blog/a.md").FindAll(Link)).IsEmpty();
    }

    [Test]
    public async Task Edit_WithoutTheRightToCreate_HasNoLink()
    {
        using var host = Host(authorizer: new FixedRightsAuthorizer([CmsRight.EditOwn, CmsRight.EditAny]));
        _ = await host.SeedAsync("a", "A");

        _ = await Assert.That(Render(host, "blog/a.md").FindAll(Link)).IsEmpty();
    }

    [Test]
    public async Task New_HasNoLink()
    {
        using var host = Host();

        _ = await Assert.That(Render(host, null).FindAll(Link)).IsEmpty();
    }
}
