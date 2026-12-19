namespace NetEvolve.ForgeCMS.Tests.Integration.Authors;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class AuthorPageTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static List<object?> L(params object?[] values) => [.. values];

    private static SeedPage Profile(string id, params (string Key, object? Value)[] values)
    {
        var meta = Meta(("name", $"Name of {id}"));
        foreach (var (key, value) in values)
        {
            meta[key] = value;
        }

        return new SeedPage($"authors/{id}.md", id, "profile body", meta);
    }

    private static SeedPage Post(int n, params (string Key, object? Value)[] values) =>
        new($"posts/p{n}.md", $"Post {n}", "x", Meta(values), StandardSite.Day.AddDays(n));

    private static IReadOnlyList<SeedPage> Pages() =>
        [
            Profile(
                "jane-doe",
                ("bio", "<b>Bio</b> of Jane"),
                ("owner", "subject-12345"),
                (
                    "links",
                    L(new Dictionary<string, object?> { ["title"] = "Blog", ["url"] = "https://example.org/jane" })
                )
            ),
            Profile("joe"),
            Post(1, ("authors", L("jane-doe"))),
            Post(2, ("authors", L("jane-doe", "joe"))),
            Post(3, ("authors", L("jane-doe")), ("draft", true)),
            Post(4, ("authors", L("jane-doe"))),
            Post(5, ("author", "Name of jane-doe")),
        ];

    private static Action<IServiceCollection> Components =>
        s =>
            s.Configure<ForgeTemplateOptions>(o =>
                o.Registrations.Add(r =>
                    r.Use<AuthorPage, TestAuthorPage>()
                        .Use<AuthorBox, TestAuthorBox>()
                        .Use<PostLayout, AuthoredPostLayout>()
                )
            );

    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        int pageSize = 10,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages ?? Pages(),
            o => o.TermPageSize = pageSize,
            Components,
            cancellationToken: ct
        );

    [Test]
    public async Task AuthorPage_ListsExactlyThePublishedPostsOfTheAuthor(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/authors/jane-doe/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<h1>Name of jane-doe</h1>");
        _ = await Assert
            .That(response.Body)
            .Contains(">Post 1</a>")
            .And.Contains(">Post 2</a>")
            .And.Contains(">Post 4</a>");
        _ = await Assert.That(response.Body).DoesNotContain(">Post 3<").And.DoesNotContain(">Post 5<");
        _ = await Assert.That(response.Body).Contains("&lt;b&gt;Bio&lt;/b&gt; of Jane");
        _ = await Assert.That(response.Body).DoesNotContain("<b>Bio</b>");
        _ = await Assert.That(response.Body).Contains("<title>Name of jane-doe</title>");
        _ = await Assert.That(response.Header("ETag")).IsNotEmpty();
        _ = await Assert
            .That(response.Body.IndexOf(">Post 4<", StringComparison.Ordinal))
            .IsLessThan(response.Body.IndexOf(">Post 1<", StringComparison.Ordinal));
    }

    [Test]
    public async Task AuthorPage_OfALanguageWithoutPostsAndProfile_IsNotFound(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [Profile("jane-doe"), Post(1, ("authors", L("jane-doe")))],
            null,
            Components,
            languages: [new SiteLanguage("en"), new SiteLanguage("fr")],
            cancellationToken: ct
        );

        _ = await Assert.That((await host.GetAsync("/authors/jane-doe/", cancellationToken: ct)).Status).IsEqualTo(200);
        _ = await Assert
            .That((await host.GetAsync("/fr/authors/jane-doe/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
        _ = await Assert.That((await host.GetAsync("/fr/authors/", cancellationToken: ct)).Status).IsEqualTo(404);
    }

    [Test]
    public async Task Output_NeverContainsTheOwnerIdentifierOrTheProfileFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        foreach (var path in new[] { "/authors/jane-doe/", "/authors/", "/posts/p1" })
        {
            var body = (await host.GetAsync(path, cancellationToken: ct)).Body;
            _ = await Assert.That(body).DoesNotContain("subject-12345").And.DoesNotContain("authors/jane-doe.md");
            _ = await Assert.That(body).DoesNotContain("profile body");
        }
    }

    [Test]
    public async Task AuthorPage_Pages_AndRedirectsTheOtherForms(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(pageSize: 2, ct: ct);

        var second = await host.GetAsync("/authors/jane-doe/page/2/", cancellationToken: ct);
        var first = await host.GetAsync("/authors/jane-doe/page/1/", "?x=1", cancellationToken: ct);
        var noSlash = await host.GetAsync("/authors/jane-doe/page/2", cancellationToken: ct);
        var plain = await host.GetAsync("/authors/jane-doe", cancellationToken: ct);

        _ = await Assert.That(second.Status).IsEqualTo(200);
        _ = await Assert
            .That(second.Body)
            .Contains("Page 2 of 2")
            .And.Contains("rel=\"prev\" href=\"/authors/jane-doe/\"");
        _ = await Assert.That(first.Status).IsEqualTo(301);
        _ = await Assert.That(first.Header("Location")).IsEqualTo("/authors/jane-doe/?x=1");
        _ = await Assert.That(noSlash.Status).IsEqualTo(301);
        _ = await Assert.That(noSlash.Header("Location")).IsEqualTo("/authors/jane-doe/page/2/");
        _ = await Assert.That(plain.Status).IsEqualTo(301);
        _ = await Assert.That(plain.Header("Location")).IsEqualTo("/authors/jane-doe/");
        _ = await Assert
            .That((await host.GetAsync("/authors/jane-doe/page/3/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
        _ = await Assert
            .That((await host.GetAsync("/authors/jane-doe/page/0/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
        _ = await Assert
            .That((await host.GetAsync("/authors/jane-doe/page/x/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
        _ = await Assert
            .That((await host.GetAsync("/authors/nobody/page/2/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
    }

    [Test]
    public async Task Overview_ListsTheAuthorsWithCounts_AndNoOverviewWithoutAProfile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        await using var empty = await StartAsync([Post(1, ("authors", L("jane-doe")))], ct: ct);

        var response = await host.GetAsync("/authors/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<h1>Authors</h1>");
        _ = await Assert.That(response.Body).Contains("<a href=\"/authors/jane-doe/\">Name of jane-doe</a> (3)");
        _ = await Assert.That(response.Body).Contains("<a href=\"/authors/joe/\">Name of joe</a> (1)");
        _ = await Assert.That((await empty.GetAsync("/authors/", cancellationToken: ct)).Status).IsEqualTo(404);
        _ = await Assert
            .That((await empty.GetAsync("/authors/jane-doe/", cancellationToken: ct)).Status)
            .IsEqualTo(404);
    }

    [Test]
    public async Task UnknownAndDraftProfiles_AreNotFound_LikeAMissingOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [Profile("hidden", ("draft", true)), Post(1, ("authors", L("hidden")))],
            ct: ct
        );

        var draft = await host.GetAsync("/authors/hidden/", cancellationToken: ct);
        var unknown = await host.GetAsync("/authors/unknown/", cancellationToken: ct);
        var overview = await host.GetAsync("/authors/", cancellationToken: ct);

        _ = await Assert.That(draft.Status).IsEqualTo(404);
        _ = await Assert.That(unknown.Status).IsEqualTo(404);
        _ = await Assert.That(overview.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Post_ShowsTheKnownAuthorsOnly_WithTheirAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                .. Pages(),
                Profile("hidden", ("draft", true)),
                Post(6, ("authors", L("jane-doe", "ghost", "Bad Id", "hidden", "joe"))),
                Post(7),
            ],
            ct: ct
        );

        var response = await host.GetAsync("/posts/p6", cancellationToken: ct);
        var without = await host.GetAsync("/posts/p7", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .Contains(
                "<li><a href=\"/authors/jane-doe/\">Name of jane-doe</a></li><li><a href=\"/authors/joe/\">Name of joe</a></li>"
            );
        _ = await Assert
            .That(response.Body)
            .DoesNotContain("ghost")
            .And.DoesNotContain("hidden")
            .And.DoesNotContain("Bad Id");
        _ = await Assert.That(without.Body).Contains("<ul class=\"authors\"></ul>");
    }

    [Test]
    public async Task HostileProfileValues_AreEncodedOnEveryPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hostile = "<img src=x onerror=alert(1)>";
        await using var host = await StartAsync(
            [
                Profile("jane-doe", ("name", hostile), ("bio", hostile), ("avatar", "javascript:alert(1)")),
                Post(1, ("authors", L("jane-doe"))),
            ],
            ct: ct
        );

        foreach (var path in new[] { "/authors/jane-doe/", "/authors/", "/posts/p1" })
        {
            var body = (await host.GetAsync(path, cancellationToken: ct)).Body;
            _ = await Assert.That(body).DoesNotContain("<img src=x").And.Contains("&lt;img src=x");
        }
    }

    [Test]
    public async Task RealContentAtTheAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [.. Pages(), new SeedPage("pages/authors/jane-doe.md", "Real page", "real body")],
            ct: ct
        );

        var real = await host.GetAsync("/authors/jane-doe", cancellationToken: ct);
        var joe = await host.GetAsync("/authors/joe/", cancellationToken: ct);
        var post = await host.GetAsync("/posts/p2", cancellationToken: ct);

        _ = await Assert.That(real.Status).IsEqualTo(200);
        _ = await Assert.That(real.Body).Contains("Real page");
        _ = await Assert.That(joe.Status).IsEqualTo(200);
        _ = await Assert.That(post.Body).DoesNotContain("/authors/jane-doe/").And.Contains("/authors/joe/");
    }

    private static ContentChanged Changed(string path) =>
        new()
        {
            ContentId = new ContentId(Guid.NewGuid()),
            Path = new ContentPath(path),
            Kind = ChangeKind.Updated,
            Version = new ContentVersion("v"),
        };

    [Test]
    public async Task Cache_AuthorPageIsServedFromTheCache_AndAnyContentChangeClearsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/authors/jane-doe/", cancellationToken: ct);
        _ = await host.GetAsync("/authors/jane-doe/", cancellationToken: ct);
        var cached = host.Parts.Counter.Renders;
        await host.PublishAsync(Changed("posts/p1.md"), ct);
        _ = await host.GetAsync("/authors/jane-doe/", cancellationToken: ct);

        _ = await Assert.That(cached).IsEqualTo(1);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task Cache_AChangedProfile_ClearsThePostPagesThatShowTheBox(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/posts/p1", cancellationToken: ct);
        _ = await host.GetAsync("/posts/p1", cancellationToken: ct);
        var cached = host.Parts.Counter.Renders;
        await host.PublishAsync(Changed("authors/jane-doe.md"), ct);
        _ = await host.GetAsync("/posts/p1", cancellationToken: ct);

        _ = await Assert.That(cached).IsEqualTo(1);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }
}
