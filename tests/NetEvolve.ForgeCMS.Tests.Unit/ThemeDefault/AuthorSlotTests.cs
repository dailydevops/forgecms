namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class AuthorSlotTests
{
    private static readonly DateTimeOffset Date = new(2026, 3, 9, 12, 0, 0, TimeSpan.Zero);

    private static readonly Uri Page = new("/authors/jane-doe/", UriKind.Relative);

    private static AuthorProfile Jane(string name = "Jane Doe", string? bio = "Writes about **nothing**.") =>
        new(
            name,
            Page,
            bio,
            new Uri("/assets/jane.png", UriKind.Relative),
            [
                new AuthorLink("Blog", new Uri("https://example.org/jane")),
                new AuthorLink("Mail", new Uri("mailto:jane@example.org")),
            ]
        );

    private static PostCardModel Card(string title) =>
        new(new Uri("/posts/first", UriKind.Relative), title, Date, "A short summary.");

    [Test]
    public async Task AuthorBox_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(AuthorBox),
                new AuthorBoxModel([Jane(), new AuthorProfile("Joe", new Uri("/authors/joe/", UriKind.Relative))])
            ),
            "html"
        );

    [Test]
    public async Task AuthorPage_MatchesSnapshot() =>
        _ = await Verify(
            await ThemeRender.SlotAsync(
                typeof(AuthorPage),
                new AuthorPageModel(
                    Jane(),
                    new PostListModel(
                        "Jane Doe",
                        [Card("First post"), Card("Second post")],
                        2,
                        3,
                        new Uri("/authors/jane-doe/", UriKind.Relative),
                        new Uri("/authors/jane-doe/page/3/", UriKind.Relative)
                    )
                )
            ),
            "html"
        );

    [Test]
    public async Task AuthorBox_WithoutAuthors_RendersNothing() =>
        _ = await Assert
            .That(await ThemeRender.SlotAsync(typeof(AuthorBox), new AuthorBoxModel([])))
            .IsEqualTo(string.Empty);

    [Test]
    public async Task PostLayout_RendersTheBoxOnlyWhenThereAreAuthors()
    {
        var without = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("Post", Date, ThemeRender.Text("Body"))
        );
        var with = await ThemeRender.SlotAsync(
            typeof(PostLayout),
            new PostModel("Post", Date, ThemeRender.Text("Body")) { Authors = [Jane()] }
        );

        _ = await Assert.That(without).DoesNotContain("forge-author");
        _ = await Assert
            .That(with)
            .Contains("forge-author")
            .And.Contains("Jane Doe")
            .And.Contains("href=\"/authors/jane-doe/\"");
    }

    [Test]
    public async Task HostileValues_AreEncoded_AndOnlyHttpLinksCarryTheRel()
    {
        var hostile = "<script>alert(1)</script>\"'&";
        var profile = new AuthorProfile(
            hostile,
            Page,
            hostile,
            null,
            [
                new AuthorLink(hostile, new Uri("https://example.org/a?x=1&y=\"2\"")),
                new AuthorLink("Plain", new Uri("http://example.org/b")),
            ]
        );

        var box = await ThemeRender.SlotAsync(typeof(AuthorBox), new AuthorBoxModel([profile]));
        var page = await ThemeRender.SlotAsync(
            typeof(AuthorPage),
            new AuthorPageModel(profile, new PostListModel("x", [], 1, 1))
        );

        foreach (var html in new[] { box, page })
        {
            _ = await Assert.That(html).DoesNotContain("<script>").And.Contains("&lt;script&gt;");
        }

        _ = await Assert.That(page).Contains("rel=\"nofollow noopener noreferrer\"");
        _ = await Assert.That(page.Split("rel=\"nofollow noopener noreferrer\"").Length - 1).IsEqualTo(2);
        _ = await Assert.That(page).DoesNotContain("mailto:").And.DoesNotContain("javascript:");
        _ = await Assert.That(page).DoesNotContain("style=").And.DoesNotContain("onclick");
    }

    [Test]
    public async Task AuthorPage_WithoutBioAvatarOrLinks_RendersNameAndPosts()
    {
        var html = await ThemeRender.SlotAsync(
            typeof(AuthorPage),
            new AuthorPageModel(new AuthorProfile("Joe", Page), new PostListModel("Joe", [Card("Only post")], 1, 1))
        );

        _ = await Assert.That(html).Contains("<h1>Joe</h1>").And.Contains("Only post");
        _ = await Assert
            .That(html)
            .DoesNotContain("<img")
            .And.DoesNotContain("forge-pager")
            .And.DoesNotContain("<ul class=\"forge-author-links");
    }
}
