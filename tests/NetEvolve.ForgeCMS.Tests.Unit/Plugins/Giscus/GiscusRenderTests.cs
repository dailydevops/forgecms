namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Giscus;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

public class GiscusRenderTests
{
    private static readonly DateTimeOffset Date = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static readonly CommentsModel Model = new(new Uri("https://example.test/posts/first"), "First post", "en");

    private static void Register(IServiceCollection s)
    {
        _ = s.AddSingleton<ISiteConfigurationProvider>(new FakeSiteConfigurationProvider());
        _ = new ForgeCmsBuilder(s).AddGiscus(o =>
        {
            o.Repo = "example-org/example-repo";
            o.RepoId = "R_example";
            o.Category = "Announcements";
            o.CategoryId = "DIC_example";
            o.ReactionsEnabled = false;
        });
    }

    [Test]
    public async Task CommentsSlot_RendersThePlaceholder_WithSettingsAsDataAttributes()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(NetEvolve.ForgeCMS.Abstractions.Templates.Comments),
            Model,
            Register
        );

        _ = await Assert.That(html).Contains("data-provider=\"giscus\"");
        _ = await Assert
            .That(html)
            .Contains("data-loader=\"/_content/NetEvolve.ForgeCMS.Plugins.Comments.Giscus/giscus-loader.js\"")
            .And.Contains("data-repo=\"example-org/example-repo\"")
            .And.Contains("data-repo-id=\"R_example\"")
            .And.Contains("data-category=\"Announcements\"")
            .And.Contains("data-category-id=\"DIC_example\"")
            .And.Contains("data-mapping=\"pathname\"")
            .And.Contains("data-reactions-enabled=\"0\"")
            .And.Contains("data-input-position=\"bottom\"")
            .And.Contains("data-theme=\"preferred_color_scheme\"")
            .And.Contains("data-lang=\"en\"");
        _ = await Assert.That(html).Contains("Load comments");
        _ = await Assert.That(html).Contains("github-general-privacy-statement");
    }

    [Test]
    public async Task CommentsSlot_InGerman_RendersTheGermanTexts()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(NetEvolve.ForgeCMS.Abstractions.Templates.Comments),
            new CommentsModel(new Uri("https://example.test/posts/first"), "First post", "de"),
            Register
        );

        _ = await Assert
            .That(html)
            .Contains("Kommentare laden")
            .And.Contains("Datenschutzerkl&#xE4;rung")
            .And.Contains("Die Kommentare stellt giscus bereit")
            .And.DoesNotContain("Load comments");
    }

    [Test]
    public async Task Placeholder_ContainsNoGiscusAddress_BeforeTheClick()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(NetEvolve.ForgeCMS.Abstractions.Templates.Comments),
            Model,
            Register
        );

        _ = await Assert.That(html).DoesNotContain("giscus.app").And.DoesNotContain("client.js");
        _ = await Assert
            .That(html)
            .Contains("<script src=\"/_content/NetEvolve.ForgeCMS.Plugins.Comments.Giscus/giscus-loader.js\"");
    }

    [Test]
    public async Task DefaultPostLayout_RendersThePlaceholder_InsideTheArticle()
    {
        var post = new PostModel("First post", Date, ThemeRender.Text("Body")) { Comments = Model };

        var html = await ThemeRender.SlotAsync(typeof(PostLayout), post, Register);

        var placeholder = html.IndexOf("data-provider=\"giscus\"", StringComparison.Ordinal);
        _ = await Assert.That(placeholder).IsGreaterThan(html.IndexOf("forge-content", StringComparison.Ordinal));
        _ = await Assert.That(placeholder).IsLessThan(html.IndexOf("</article>", StringComparison.Ordinal));
    }
}
