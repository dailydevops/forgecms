namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using TUnit.Assertions.Enums;

public class AuthorMapTests
{
    private static readonly string[] ByName = ["b", "z", "a"];

    private static Dictionary<string, object?> Fm(params (string Key, object? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value);

    private static List<object?> L(params object?[] values) => [.. values];

    private static AuthorSource Profile(string stem, params (string Key, object? Value)[] values) =>
        new(new ContentPath($"authors/{stem}.md"), stem, Fm(values));

    private static AuthorSource Jane(params (string Key, object? Value)[] extra) =>
        Profile("jane-doe", [("name", "Jane Doe"), .. extra]);

    private static TermSource Post(string name, params (string Key, object? Value)[] values) =>
        new(new ContentPath($"posts/{name}.md"), name, null, Fm(values));

    private static AuthorMap Build(
        AuthorSource[] profiles,
        TermSource[]? posts = null,
        AuthorSource[]? fallback = null
    ) => AuthorMap.Build(profiles, fallback ?? [], posts ?? []);

    private static string[] Codes(AuthorMap map) => [.. map.Warnings.Select(w => w.Code)];

    [Test]
    public async Task Listing_HasExactlyThePostsThatNameTheAuthor()
    {
        var map = Build(
            [Jane()],
            [
                Post("a", ("authors", L("jane-doe"))),
                Post("b", ("authors", "jane-doe")),
                Post("c", ("authors", L("someone-else"))),
                Post("d", ("author", "Jane Doe")),
                Post("e"),
            ]
        );

        var listing = map.Listing("jane-doe", 1, 10);

        _ = await Assert.That(listing).IsNotNull();
        _ = await Assert.That(listing!.Items.Paths.Select(p => p.Value)).IsEquivalentTo(["posts/a.md", "posts/b.md"]);
        _ = await Assert.That(listing.Items.TotalCount).IsEqualTo(2);
        _ = await Assert.That(listing.Author.Name).IsEqualTo("Jane Doe");
        _ = await Assert.That(listing.Author.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Listing_PagesAndIsNullForAnUnknownAuthor()
    {
        var posts = Enumerable.Range(1, 5).Select(n => Post($"p{n}", ("authors", L("jane-doe")))).ToArray();
        var map = Build([Jane()], posts);

        var second = map.Listing("jane-doe", 2, 2);

        _ = await Assert.That(second!.Items.Paths.Count).IsEqualTo(2);
        _ = await Assert.That(second.Items.TotalCount).IsEqualTo(5);
        _ = await Assert.That(map.Listing("jane-doe", 9, 2)!.Items.Paths).IsEmpty();
        _ = await Assert.That(map.Listing("nobody", 1, 2)).IsNull();
    }

    [Test]
    public async Task AProfileWithoutPosts_StillHasAPage()
    {
        var map = Build([Jane()]);

        _ = await Assert.That(map.Listing("jane-doe", 1, 10)!.Items.TotalCount).IsEqualTo(0);
        _ = await Assert.That(map.Authors().Select(a => a.Id)).IsEquivalentTo(["jane-doe"]);
    }

    [Test]
    [Arguments("Jane Doe")]
    [Arguments("../jane-doe")]
    [Arguments("jane/doe")]
    [Arguments("JANE-DOE")]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("jane\u0000doe")]
    public async Task InvalidIdentifier_IsIgnoredWithAWarning_AndThePostStaysListedForOthers(string text)
    {
        var map = Build([Jane()], [Post("a", ("authors", L(text, "jane-doe")))]);

        _ = await Assert.That(Codes(map)).IsEquivalentTo([ContentDiagnosticCodes.InvalidAuthor]);
        _ = await Assert.That(map.Listing("jane-doe", 1, 10)!.Items.TotalCount).IsEqualTo(1);
        _ = await Assert.That(map.Warnings[0].File).IsEqualTo("posts/a.md");
    }

    [Test]
    public async Task NotTextOrList_AndNonTextEntries_AreInvalid()
    {
        var map = Build(
            [Jane()],
            [
                Post("a", ("authors", Fm(("x", "y")))),
                Post("b", ("authors", L(5, "jane-doe"))),
                Post("c", ("authors", 7)),
            ]
        );

        _ = await Assert.That(Codes(map).Count(c => c == ContentDiagnosticCodes.InvalidAuthor)).IsEqualTo(3);
        _ = await Assert.That(map.Listing("jane-doe", 1, 10)!.Items.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task UnknownIdentifier_WarnsAndTheListingsStayIntact()
    {
        var map = Build([Jane()], [Post("a", ("authors", L("ghost", "jane-doe")))]);

        _ = await Assert.That(Codes(map)).IsEquivalentTo([ContentDiagnosticCodes.UnknownAuthor]);
        _ = await Assert.That(map.Listing("ghost", 1, 10)).IsNull();
        _ = await Assert.That(map.Listing("jane-doe", 1, 10)!.Items.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task MoreThanTenIdentifiers_TheRestIsIgnoredWithOneWarning()
    {
        var names = Enumerable.Range(1, 12).Select(n => $"a{n}").ToArray();
        var map = Build([.. names.Select(n => Profile(n, ("name", n)))], [Post("p", ("authors", L([.. names])))]);

        _ = await Assert.That(Codes(map)).IsEquivalentTo([ContentDiagnosticCodes.AuthorLimitExceeded]);
        _ = await Assert.That(map.Listing("a10", 1, 10)!.Items.TotalCount).IsEqualTo(1);
        _ = await Assert.That(map.Listing("a11", 1, 10)!.Items.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task DuplicateIdentifiers_CountOnce()
    {
        var map = Build([Jane()], [Post("a", ("authors", L("jane-doe", "jane-doe")))]);

        _ = await Assert.That(map.Listing("jane-doe", 1, 10)!.Items.TotalCount).IsEqualTo(1);
        _ = await Assert.That(map.Warnings).IsEmpty();
    }

    [Test]
    public async Task Identifiers_ReadsTheSameRulesWithoutWarnings()
    {
        var ids = AuthorMap.Identifiers(Fm(("authors", L("jane-doe", "Bad Id", "jane-doe", "joe"))));

        _ = await Assert.That(ids).IsEquivalentTo(["jane-doe", "joe"]);
        _ = await Assert.That(AuthorMap.Identifiers(Fm(("author", "Jane Doe")))).IsEmpty();
        _ = await Assert.That(AuthorMap.Identifiers(Fm(("authors", 3)))).IsEmpty();
    }

    [Test]
    public async Task Profile_FileNameInSlugForm_IsTheIdentifier()
    {
        var map = Build([Profile("Jane Doe", ("name", "Jane"))]);

        _ = await Assert.That(map.Authors().Select(a => a.Id)).IsEquivalentTo(["jane-doe"]);
    }

    [Test]
    public async Task Profile_WithoutAUsableIdentifier_IsIgnoredWithAWarning()
    {
        var map = Build([
            Profile("!!!", ("name", "X")),
            new(new ContentPath("authors/sub/deep.md"), null, Fm(("name", "Y"))),
        ]);

        _ = await Assert.That(map.Authors()).IsEmpty();
        _ = await Assert
            .That(Codes(map))
            .IsEquivalentTo([ContentDiagnosticCodes.InvalidAuthorProfile, ContentDiagnosticCodes.InvalidAuthorProfile]);
    }

    [Test]
    public async Task Profile_WithoutAName_OrWithATooLongName_IsIgnoredWithAWarning()
    {
        var map = Build([
            Profile("a"),
            Profile("b", ("name", 5)),
            Profile("c", ("name", new string('x', 101))),
            Profile("d", ("name", " \u0001 ")),
        ]);

        _ = await Assert.That(map.Authors()).IsEmpty();
        _ = await Assert.That(map.Warnings.Count).IsEqualTo(4);
        _ = await Assert.That(map.Warnings.All(w => w.Code == ContentDiagnosticCodes.InvalidAuthorProfile)).IsTrue();
        _ = await Assert.That(map.Warnings.Select(w => w.File)).Contains("authors/a.md");
    }

    [Test]
    public async Task Profile_KeepsMarkupAsPlainText_AndRemovesControlCharacters()
    {
        var map = Build([
            Jane(("bio", "<script>alert(1)</script>\r\nSecond\u0007 line\u202E")),
            Profile("x", ("name", "<b>X</b>\u0000\n")),
        ]);

        var jane = map.Authors().Single(a => a.Id == "jane-doe");
        var other = map.Authors().Single(a => a.Id == "x");

        _ = await Assert.That(jane.Bio).IsEqualTo("<script>alert(1)</script>\nSecond line");
        _ = await Assert.That(other.Name).IsEqualTo("<b>X</b>");
        _ = await Assert.That(map.Warnings).IsEmpty();
    }

    [Test]
    public async Task Bio_TooLongOrNotText_IsIgnoredWithAWarning()
    {
        var map = Build([Jane(("bio", new string('x', 1001))), Profile("b", ("name", "B"), ("bio", 3))]);

        _ = await Assert.That(map.Authors().All(a => a.Bio is null)).IsTrue();
        _ = await Assert.That(map.Warnings.Count).IsEqualTo(2);
        _ = await Assert.That(map.Warnings.All(w => w.Code == ContentDiagnosticCodes.InvalidAuthorProfile)).IsTrue();
    }

    [Test]
    public async Task Bio_OfExactlyTheLimit_IsKept()
    {
        var map = Build([Profile("jane-doe", ("bio", new string('x', 1000)), ("name", new string('n', 100)))]);

        _ = await Assert.That(map.Authors().Single().Bio!.Length).IsEqualTo(1000);
        _ = await Assert.That(map.Authors().Single().Name.Length).IsEqualTo(100);
        _ = await Assert.That(map.Warnings).IsEmpty();
    }

    [Test]
    [Arguments("/assets/jane.png", true)]
    [Arguments("/a/b.webp", true)]
    [Arguments("https://example.org/a.png", false)]
    [Arguments("http://example.org/a.png", false)]
    [Arguments("//example.org/a.png", false)]
    [Arguments("/a//b.png", false)]
    [Arguments("javascript:alert(1)", false)]
    [Arguments("data:image/png;base64,AAAA", false)]
    [Arguments("jane.png", false)]
    [Arguments("/../secret.png", false)]
    [Arguments("/a/../b.png", false)]
    [Arguments("/a/./b.png", false)]
    [Arguments("/a\\b.png", false)]
    [Arguments("/a\u0001b.png", false)]
    [Arguments("/a b.png", false)]
    [Arguments("/a.png?x=1", false)]
    [Arguments("/a.png#x", false)]
    [Arguments("", false)]
    public async Task Avatar_OnlyASiteRelativeAddress(string avatar, bool kept)
    {
        ArgumentNullException.ThrowIfNull(avatar);
        var map = Build([Jane(("avatar", avatar))]);

        var author = map.Authors().Single();
        _ = await Assert.That(author.Avatar?.OriginalString).IsEqualTo(kept ? avatar : null);
        _ = await Assert.That(map.Warnings.Count).IsEqualTo(kept || avatar.Length == 0 ? 0 : 1);
    }

    [Test]
    public async Task Avatar_TooLong_OrNotText_IsIgnored()
    {
        var map = Build([Jane(("avatar", "/" + new string('a', 500))), Profile("b", ("name", "B"), ("avatar", 4))]);

        _ = await Assert.That(map.Authors().All(a => a.Avatar is null)).IsTrue();
        _ = await Assert.That(map.Warnings.Count).IsEqualTo(2);
    }

    private static Dictionary<string, object?> Link(object? title, object? url) => Fm(("title", title), ("url", url));

    [Test]
    public async Task Links_OnlyHttpAndHttps_EverythingElseIsIgnoredWithAWarning()
    {
        var map = Build([
            Jane(
                (
                    "links",
                    L(
                        Link("Blog", "https://example.org/jane"),
                        Link("Site", "http://example.org"),
                        Link("Mail", "mailto:jane@example.org"),
                        Link("Script", "javascript:alert(1)"),
                        Link("Data", "data:text/html,x"),
                        Link("Relative", "/about"),
                        Link("Protocol", "//example.org"),
                        Link("File", "file:///etc/passwd"),
                        Link("Control", "https://example.org/\u0001"),
                        Link("Space", "https://exa mple.org")
                    )
                )
            ),
        ]);

        var links = map.Authors().Single().Links;

        _ = await Assert
            .That(links.Select(l => l.Url.AbsoluteUri))
            .IsEquivalentTo(["https://example.org/jane", "http://example.org/"]);
        _ = await Assert.That(links.Select(l => l.Title)).IsEquivalentTo(["Blog", "Site"]);
        _ = await Assert.That(map.Warnings.Count).IsEqualTo(8);
        _ = await Assert.That(map.Warnings.All(w => w.Code == ContentDiagnosticCodes.InvalidAuthorLink)).IsTrue();
    }

    [Test]
    public async Task Links_MalformedEntries_AreIgnoredWithAWarning()
    {
        var map = Build([
            Jane(
                (
                    "links",
                    L(
                        Link("", "https://example.org"),
                        Link("NoUrl", null),
                        "text",
                        Link(7, "https://example.org"),
                        Link("Secret", "https://user:pw@example.org/")
                    )
                )
            ),
        ]);

        _ = await Assert.That(map.Authors().Single().Links).IsEmpty();
        _ = await Assert.That(map.Warnings.Count).IsEqualTo(5);
    }

    [Test]
    public async Task Links_LimitsOfCountTitleAndAddress()
    {
        var many = Enumerable.Range(1, 12).Select(n => (object?)Link($"L{n}", $"https://example.org/{n}")).ToList();
        var map = Build([
            Jane(("links", many)),
            Profile(
                "b",
                ("name", "B"),
                (
                    "links",
                    L(
                        Link(new string('t', 101), "https://example.org"),
                        Link("ok", "https://example.org/" + new string('u', 500)),
                        Link(new string('t', 100), "https://example.org")
                    )
                )
            ),
            Profile("c", ("name", "C"), ("links", "https://example.org")),
        ]);

        _ = await Assert.That(map.Authors().Single(a => a.Id == "jane-doe").Links.Count).IsEqualTo(10);
        _ = await Assert.That(map.Authors().Single(a => a.Id == "b").Links.Count).IsEqualTo(1);
        _ = await Assert.That(map.Authors().Single(a => a.Id == "c").Links).IsEmpty();
        _ = await Assert.That(Codes(map).Count(c => c == ContentDiagnosticCodes.InvalidAuthorLink)).IsEqualTo(4);
    }

    [Test]
    public async Task Links_TextIsPlain_ControlCharactersRemoved()
    {
        var map = Build([Jane(("links", L(Link("<i>x</i>\u0007", "https://example.org"))))]);

        _ = await Assert.That(map.Authors().Single().Links.Single().Title).IsEqualTo("<i>x</i>");
    }

    [Test]
    public async Task MoreThan1000Profiles_TheRestIsIgnoredWithOneWarning()
    {
        var profiles = Enumerable.Range(1, 1001).Select(n => Profile($"a{n:0000}", ("name", "N"))).ToArray();
        var map = Build(profiles);

        _ = await Assert.That(map.Authors().Count).IsEqualTo(1000);
        _ = await Assert.That(Codes(map)).IsEquivalentTo([ContentDiagnosticCodes.AuthorLimitExceeded]);
        _ = await Assert.That(map.Listing("a1001", 1, 1)).IsNull();
    }

    [Test]
    public async Task TwoFilesWithTheSameIdentifier_TheFirstInOrdinalOrderWins_WithAWarning()
    {
        var map = Build([Profile("Jane Doe", ("name", "Second")), Profile("jane-doe", ("name", "First"))]);

        _ = await Assert.That(map.Authors().Single().Name).IsEqualTo("Second");
        _ = await Assert.That(Codes(map)).IsEquivalentTo([ContentDiagnosticCodes.InvalidAuthorProfile]);
        _ = await Assert.That(map.Warnings[0].File).IsEqualTo("authors/jane-doe.md");
    }

    [Test]
    public async Task Fallback_FillsMissingIdentifiersOnly_AndIsQuiet()
    {
        var own = Profile("jane-doe", ("name", "Jane (de)"));
        var fallback = new[]
        {
            Profile("jane-doe", ("name", "Jane (en)")),
            Profile("joe", ("name", "Joe (en)"), ("bio", new string('x', 2000))),
        };

        var map = Build([own], [Post("a", ("authors", L("joe")))], fallback);

        _ = await Assert.That(map.Authors().Select(a => a.Name)).IsEquivalentTo(["Jane (de)", "Joe (en)"]);
        _ = await Assert.That(map.Listing("joe", 1, 10)!.Items.TotalCount).IsEqualTo(1);
        _ = await Assert.That(map.Warnings).IsEmpty();
    }

    [Test]
    public async Task Remove_DropsTheAuthor()
    {
        var map = Build([Jane(), Profile("joe", ("name", "Joe"))]);

        map.Remove(["jane-doe"]);

        _ = await Assert.That(map.Authors().Select(a => a.Id)).IsEquivalentTo(["joe"]);
        _ = await Assert.That(map.Listing("jane-doe", 1, 1)).IsNull();
    }

    [Test]
    public async Task Authors_AreOrderedByNameThenIdentifier()
    {
        var map = Build([
            Profile("z", ("name", "alpha")),
            Profile("a", ("name", "Beta")),
            Profile("b", ("name", "alpha")),
        ]);

        _ = await Assert
            .That(map.Authors().Select(a => a.Id).ToArray())
            .IsEquivalentTo(ByName, CollectionOrdering.Matching);
    }

    [Test]
    public async Task AddressesAreBuiltFromTheIdentifier()
    {
        _ = await Assert.That(AuthorAddresses.Overview).IsEqualTo("/authors/");
        _ = await Assert.That(AuthorAddresses.Author("jane-doe")).IsEqualTo("/authors/jane-doe/");
        _ = await Assert.That(AuthorAddresses.Page("jane-doe", 3)).IsEqualTo("/authors/jane-doe/page/3/");
    }
}
