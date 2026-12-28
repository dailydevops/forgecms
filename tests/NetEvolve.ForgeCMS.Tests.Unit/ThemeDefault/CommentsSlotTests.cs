namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;

public class CommentsSlotTests
{
    private static readonly DateTimeOffset Date = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static PostModel Post(CommentsModel? comments) =>
        new("First post", Date, ThemeRender.Text("Body")) { Comments = comments };

    private static CommentsModel Model() => new(new Uri("https://example.test/posts/first"), "First post", "en");

    private static void Register(IServiceCollection s) =>
        _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<Comments, CommentsMarker>()));

    [Test]
    public async Task PostLayout_RendersTheRegisteredComponent_AfterTheBody_BeforeTheEndOfTheArticle()
    {
        var html = await ThemeRender.SlotAsync(typeof(PostLayout), Post(Model()), Register);

        _ = await Assert.That(html).Contains("First post|https://example.test/posts/first|en");
        var content = html.IndexOf("forge-content", StringComparison.Ordinal);
        var comments = html.IndexOf("test-comments", StringComparison.Ordinal);
        var end = html.IndexOf("</article>", StringComparison.Ordinal);
        _ = await Assert.That(content).IsGreaterThan(-1);
        _ = await Assert.That(comments).IsGreaterThan(content);
        _ = await Assert.That(end).IsGreaterThan(comments);
        _ = await Assert.That(html[(comments + 1)..end]).DoesNotContain("<article");
    }

    [Test]
    public async Task PostLayout_WithoutARegisteredComponent_IsIdenticalToAPostWithoutComments()
    {
        var with = await ThemeRender.SlotAsync(typeof(PostLayout), Post(Model()));
        var without = await ThemeRender.SlotAsync(typeof(PostLayout), Post(null));

        _ = await Assert.That(with).IsEqualTo(without);
    }

    [Test]
    public async Task PostLayout_WithoutComments_RendersNothing_EvenWithARegisteredComponent()
    {
        var html = await ThemeRender.SlotAsync(typeof(PostLayout), Post(null), Register);

        _ = await Assert.That(html).DoesNotContain("test-comments");
    }
}
