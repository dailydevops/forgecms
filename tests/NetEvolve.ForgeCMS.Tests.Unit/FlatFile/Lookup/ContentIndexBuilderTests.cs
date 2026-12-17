namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Lookup;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Lookup;

public class ContentIndexBuilderTests
{
    private static CollectionDefinition Pages(string pattern = "/{path}", string name = "pages") =>
        new(name, name, new UrlPattern(pattern), null, "PageLayout");

    private static LookupFile F(string path, params (string Key, object? Value)[] fm) =>
        new(path, fm.ToDictionary(p => p.Key, p => p.Value), "body of " + path);

    private static string[] Routes(ContentIndexResult r) => [.. r.Entries.Select(e => e.Route)];

    private static ContentIndexResult Build(CollectionDefinition c, params LookupFile[] files) =>
        ContentIndexBuilder.Build(c, files);

    [Test]
    public async Task Rank1_IndexMd_ServesFolderUrl()
    {
        var r = Build(Pages(), F("a/b/index.md"));

        _ = await Assert.That(r.Entries.Single(e => e.Kind == LookupEntryKind.Page).Route).IsEqualTo("/a/b");
    }

    [Test]
    public async Task Rank2_PlainMd_ServesFileUrl()
    {
        var r = Build(Pages(), F("a/b.md"));

        _ = await Assert.That(r.Entries.Single(e => e.Kind == LookupEntryKind.Page).Route).IsEqualTo("/a/b");
    }

    [Test]
    public async Task Rank1BeatsRank2_WithWarning()
    {
        var r = Build(Pages(), F("about.md"), F("about/index.md"));

        _ = await Assert
            .That(r.Entries.Single(e => e.Kind == LookupEntryKind.Page).Path.Value)
            .IsEqualTo("pages/about/index.md");
        _ = await Assert
            .That(r.Warnings.Single())
            .IsEqualTo(
                new LookupWarning(
                    LookupWarning.IgnoredPage,
                    "'about.md' is ignored: 'about/index.md' serves '/about'.",
                    "about.md"
                )
            );
    }

    [Test]
    public async Task Rank2BeatsRank3_OverviewIgnoredWithWarning()
    {
        var r = Build(Pages(), F("docs.md"), F("docs/_index.md"), F("docs/x.md"));

        _ = await Assert.That(r.Entries.Single(e => e.Route == "/docs").Kind).IsEqualTo(LookupEntryKind.Page);
        _ = await Assert.That(r.Warnings.Single().Code).IsEqualTo(LookupWarning.IgnoredOverview);
        _ = await Assert.That(r.Warnings.Single().Path).IsEqualTo("docs/_index.md");
    }

    [Test]
    public async Task Rank2BeatsAutomaticOverview_WithoutWarning()
    {
        var r = Build(Pages(), F("docs.md"), F("docs/x.md"));

        _ = await Assert.That(r.Warnings).IsEmpty();
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/docs").Kind).IsEqualTo(LookupEntryKind.Page);
    }

    [Test]
    public async Task IndexBesideSectionFile_NoWarning_SectionExposed()
    {
        var r = Build(Pages(), F("docs/index.md"), F("docs/_index.md", ("title", "Docs")));

        var page = r.Entries.Single(e => e.Route == "/docs");
        _ = await Assert.That(r.Warnings).IsEmpty();
        _ = await Assert.That(page.Section!.Path.Value).IsEqualTo("pages/docs/_index.md");
        _ = await Assert.That(page.Section.Body).IsEqualTo("body of docs/_index.md");
        _ = await Assert.That(page.Section.FrontMatter["title"]).IsEqualTo("Docs");
    }

    [Test]
    public async Task SectionOverview_UsesSectionFileAndTitle()
    {
        var r = Build(Pages(), F("docs/_index.md", ("title", "Documentation")), F("docs/a.md"));

        var overview = r.Entries.Single(e => e.Kind == LookupEntryKind.SectionOverview && e.Route != "/");
        _ = await Assert.That(overview.Route).IsEqualTo("/docs");
        _ = await Assert.That(overview.Title).IsEqualTo("Documentation");
        _ = await Assert.That(overview.Path.Value).IsEqualTo("pages/docs/_index.md");
        _ = await Assert.That(overview.Section).IsNotNull();
    }

    [Test]
    public async Task SectionOverview_WithoutTitleInSectionFile_UsesDefault()
    {
        var r = Build(Pages(), F("getting-started/_index.md"), F("getting-started/a.md"));

        _ = await Assert
            .That(r.Entries.Single(e => e.Kind == LookupEntryKind.SectionOverview && e.Route != "/").Title)
            .IsEqualTo("Getting started");
    }

    [Test]
    public async Task AutomaticOverview_DefaultTitleAndFolderPath()
    {
        var r = Build(Pages(), F("my_docs/deep/a.md"));

        var docs = r.Entries.Single(e => e.Route == "/my_docs");
        _ = await Assert.That(docs.Title).IsEqualTo("My docs");
        _ = await Assert.That(docs.Path.Value).IsEqualTo("pages/my_docs");
        _ = await Assert.That(docs.Section).IsNull();
        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/", "/my_docs", "/my_docs/deep", "/my_docs/deep/a"]);
    }

    [Test]
    public async Task RootOverview_WhenNoRootIndex_UsesCollectionName()
    {
        var r = Build(Pages(), F("a.md"));

        var root = r.Entries.Single(e => e.Route == "/");
        _ = await Assert.That(root.Kind).IsEqualTo(LookupEntryKind.SectionOverview);
        _ = await Assert.That(root.Title).IsEqualTo("pages");
        _ = await Assert.That(root.Path.Value).IsEqualTo("pages");
    }

    [Test]
    public async Task RootIndex_ServesSlash_WithoutRootOverview()
    {
        var r = Build(Pages(), F("index.md", ("title", "Home")), F("_index.md"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/"]);
        _ = await Assert.That(r.Warnings).IsEmpty();
    }

    [Test]
    public async Task RootIndexWithoutTitle_UsesCollectionNameAsDefault()
    {
        var r = Build(Pages(), F("index.md"), F("docs/index.md"));

        _ = await Assert.That(r.Entries.Single(e => e.Route == "/").Title).IsEqualTo("pages");
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/docs").Title).IsEqualTo("Docs");
    }

    [Test]
    public async Task OtherMdBesideIndex_StaysPage()
    {
        var r = Build(Pages(), F("about/index.md"), F("about/team.md"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/", "/about", "/about/team"]);
    }

    [Test]
    public async Task NonMarkdownBesideIndex_IsPageAsset_AlsoAtRoot()
    {
        var r = Build(
            Pages(),
            F("index.md"),
            new LookupFile("logo.svg"),
            F("about/index.md"),
            new LookupFile("about/team.jpg"),
            new LookupFile("about/img/x.jpg"),
            new LookupFile("loose/a.md"),
            new LookupFile("loose/b.png")
        );

        var assets = r.Entries.Where(e => e.Kind == LookupEntryKind.PageAsset).ToList();
        _ = await Assert.That(assets.Select(a => a.Route)).IsEquivalentTo(["/logo.svg", "/about/team.jpg"]);
        _ = await Assert
            .That(assets.Select(a => a.Path.Value))
            .IsEquivalentTo(["pages/logo.svg", "pages/about/team.jpg"]);
    }

    [Test]
    public async Task Cascade_PageWinsNearerWinsShallowMerge()
    {
        var cascade = new Dictionary<object, object>
        {
            ["showToc"] = true,
            ["color"] = "red",
            ["nested"] = "x",
        };
        var r = Build(
            Pages(),
            F("docs/_index.md", ("title", "D"), ("cascade", cascade), ("notCascaded", 1)),
            F("docs/sub/_index.md", ("cascade", new Dictionary<string, object?> { ["color"] = "blue" })),
            F("docs/a.md"),
            F("docs/sub/b.md", ("nested", "own")),
            F("other.md")
        );

        var a = r.Entries.Single(e => e.Route == "/docs/a").Metadata;
        var b = r.Entries.Single(e => e.Route == "/docs/sub/b").Metadata;
        _ = await Assert.That(a["color"]).IsEqualTo("red");
        _ = await Assert.That((bool)a["showToc"]!).IsTrue();
        _ = await Assert.That(a.ContainsKey("notCascaded")).IsFalse();
        _ = await Assert.That(a.ContainsKey("title")).IsFalse();
        _ = await Assert.That(b["color"]).IsEqualTo("blue");
        _ = await Assert.That(b["nested"]).IsEqualTo("own");
        _ = await Assert.That((bool)b["showToc"]!).IsTrue();
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/other").Metadata.ContainsKey("showToc")).IsFalse();
    }

    [Test]
    public async Task Cascade_PageKeyWins_AndNonMapCascadeIsIgnored()
    {
        var r = Build(
            Pages(),
            F("a/_index.md", ("cascade", new Dictionary<string, object?> { ["k"] = "section" })),
            F("a/p.md", ("k", "page")),
            F("b/_index.md", ("cascade", "scalar")),
            F("b/p.md")
        );

        _ = await Assert.That(r.Entries.Single(e => e.Route == "/a/p").Metadata["k"]).IsEqualTo("page");
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/b/p").Metadata.ContainsKey("cascade")).IsFalse();
    }

    [Test]
    public async Task Section_IsNearestSectionFile()
    {
        var r = Build(Pages(), F("_index.md"), F("a/_index.md"), F("a/x/p.md"), F("q.md"));

        _ = await Assert
            .That(r.Entries.Single(e => e.Route == "/a/x/p").Section!.Path.Value)
            .IsEqualTo("pages/a/_index.md");
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/q").Section!.Path.Value).IsEqualTo("pages/_index.md");
    }

    [Test]
    [Arguments(true, true)]
    [Arguments("true", true)]
    [Arguments("nope", false)]
    [Arguments(5, false)]
    public async Task Draft_IsFlaggedAndNeverCreatesOverview(object value, bool draft)
    {
        var r = Build(Pages(), F("d/p.md", ("draft", value)));

        _ = await Assert.That(r.Entries.Single(e => e.Route == "/d/p").IsDraft).IsEqualTo(draft);
        _ = await Assert.That(r.Entries.Any(e => e.Route == "/d")).IsEqualTo(!draft);
    }

    [Test]
    public async Task IgnoredNames()
    {
        var r = Build(
            Pages(),
            F(".hidden/a.md"),
            F("x/.secret.md"),
            F("x/_draft.md"),
            F("Index.md"),
            F("y/README.MD"),
            F("ok/a.md"),
            new LookupFile("ok/_x.png")
        );

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/", "/ok", "/ok/a", "/Index"]);
    }

    [Test]
    public async Task Table_IsOrderedByRouteOrdinal()
    {
        var r = Build(Pages(), F("b.md"), F("B.md"), F("a.md"));

        _ = await Assert
            .That(Routes(r))
            .IsEquivalentTo(["/", "/B", "/a", "/b"])
            .And.IsOrderedBy(x => x, StringComparer.Ordinal);
    }

    [Test]
    public async Task PatternPrefix_IsKept()
    {
        var r = Build(Pages("/docs/{path}"), F("index.md"), F("a.md"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/docs", "/docs/a"]);
    }

    private static CollectionDefinition Posts => Pages("/posts/{slug}", "posts");

    [Test]
    public async Task Slug_StripsDatePrefixAndSubfolders_OverviewOnlyAtRoot()
    {
        var r = Build(Posts, F("2027/2027-01-15-release-1-0.md"), F("deep/er/plain.md"), F("2027/_index.md"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/posts", "/posts/plain", "/posts/release-1-0"]);
        var root = r.Entries.Single(e => e.Route == "/posts");
        _ = await Assert.That(root.Kind).IsEqualTo(LookupEntryKind.SectionOverview);
        _ = await Assert.That(root.Title).IsEqualTo("posts");
    }

    [Test]
    public async Task Slug_IndexUsesFolderName_AndAssetsFollow()
    {
        var r = Build(Posts, F("my-post/index.md"), new LookupFile("my-post/a.png"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/posts", "/posts/my-post", "/posts/my-post/a.png"]);
    }

    [Test]
    public async Task Slug_RootPattern_RootIndexServesRoot()
    {
        var r = Build(Pages("/{slug}"), F("index.md"), F("a.md"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/", "/a"]);
    }

    [Test]
    public async Task Slug_Collision_LeavesRouteOutAndWarnsNamingBothFiles()
    {
        var r = Build(Posts, F("2027/2027-01-15-same.md"), F("2028/same.md"), F("other.md"));

        _ = await Assert.That(Routes(r)).IsEquivalentTo(["/posts", "/posts/other"]);
        var warning = await Assert.That(r.Warnings).HasSingleItem();
        _ = await Assert.That(warning!.Code).IsEqualTo(LookupWarning.DuplicateRoute);
        _ = await Assert
            .That(warning.Message)
            .Contains("/posts/same")
            .And.Contains("2027/2027-01-15-same.md")
            .And.Contains("2028/same.md");
        _ = await Assert.That(warning.Path).IsEqualTo("2027/2027-01-15-same.md");
    }

    [Test]
    public async Task Slug_IndexMdAndPlainMdCollide_LeavesRouteOutAndKeepsAssetsOut()
    {
        var r = Build(Posts, F("a/index.md"), F("a.md"), new LookupFile("a/x.png"));

        _ = await Assert.That(Routes(r)).IsEmpty();
        _ = await Assert.That(r.Warnings.Single().Code).IsEqualTo(LookupWarning.DuplicateRoute);
    }

    [Test]
    public async Task Permalink_Valid_IsExposedOnTheEntryFromTheOwnFrontMatter()
    {
        var r = Build(
            Pages(),
            F("a.md", ("permalink", "/x/y")),
            F("docs/_index.md", ("cascade", new Dictionary<object, object> { ["permalink"] = "/z" })),
            F("docs/b.md")
        );

        _ = await Assert.That(r.Entries.Single(e => e.Route == "/a").Permalink).IsEqualTo("/x/y");
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/docs/b").Permalink).IsNull();
        _ = await Assert.That(r.Warnings).IsEmpty();
    }

    [Test]
    [Arguments("/a\0b", "'/a\\u0000b'")]
    [Arguments("/a\r\nSet-Cookie: x", "'/a\\u000d\\u000aSet-Cookie: x'")]
    [Arguments("/\u202e", "'/\\u202e'")]
    [Arguments("//evil.example", "'//evil.example'")]
    [Arguments("/\ud800", "'/\ud800'")]
    public async Task Permalink_Invalid_WarnsWithFileAndSanitizedValue(string value, string shown)
    {
        var r = Build(Pages(), F("a.md", ("permalink", value)));

        var warning = await Assert.That(r.Warnings).HasSingleItem();
        _ = await Assert.That(warning!.Code).IsEqualTo(LookupWarning.InvalidPermalink);
        _ = await Assert.That(warning.Path).IsEqualTo("a.md");
        _ = await Assert.That(warning.Message).Contains("a.md").And.Contains(shown);
        _ = await Assert.That(r.Entries.Single(e => e.Route == "/a").Permalink).IsNull();
    }

    [Test]
    public async Task Permalink_NonStringAndTooLongValues_WarnWithoutDumpingTheValue()
    {
        var r = Build(
            Pages(),
            F("a.md", ("permalink", 42)),
            F("b.md", ("permalink", null)),
            F("c.md", ("permalink", "/" + new string('x', 5000)))
        );

        _ = await Assert
            .That(r.Warnings.Select(w => w.Code).Distinct())
            .IsEquivalentTo([LookupWarning.InvalidPermalink]);
        _ = await Assert.That(r.Warnings.Count).IsEqualTo(3);
        _ = await Assert.That(r.Warnings.All(w => w.Message.Length < 400)).IsTrue();
        _ = await Assert.That(r.Warnings[0].Message).Contains("Int32");
        _ = await Assert.That(r.Warnings[1].Message).Contains("null");
        _ = await Assert.That(r.Entries.All(e => e.Permalink is null)).IsTrue();
    }

    [Test]
    public async Task ConceptExample_ProducesExactlyTheListedUrls()
    {
        var pages = Build(
            Pages(),
            F("index.md"),
            F("about.md"),
            F(
                "docs/_index.md",
                ("title", "Documentation"),
                ("cascade", new Dictionary<string, object?> { ["showToc"] = true })
            ),
            F("docs/getting-started/index.md"),
            new LookupFile("docs/getting-started/diagram.png"),
            F("docs/configuration.md")
        );
        var posts = Build(Posts, F("2027/2027-01-15-release-1-0.md"));

        _ = await Assert
            .That(Routes(pages))
            .IsEquivalentTo([
                "/",
                "/about",
                "/docs",
                "/docs/configuration",
                "/docs/getting-started",
                "/docs/getting-started/diagram.png",
            ]);
        _ = await Assert.That(Routes(posts)).IsEquivalentTo(["/posts", "/posts/release-1-0"]);
        _ = await Assert
            .That((bool)pages.Entries.Single(e => e.Route == "/docs/configuration").Metadata["showToc"]!)
            .IsTrue();
        _ = await Verify(
            new
            {
                pages = pages.Entries,
                pagesWarnings = pages.Warnings,
                posts = posts.Entries,
            }
        );
    }

    [Test]
    public async Task Warnings_MatchSnapshot()
    {
        var r = Build(Pages(), F("about.md"), F("about/index.md"), F("docs.md"), F("docs/_index.md"), F("docs/a.md"));

        _ = await Verify(r.Warnings);
    }

    [Test]
    public async Task DuplicateRouteWarning_MatchesSnapshot()
    {
        var r = Build(Posts, F("2027/2027-01-15-same.md"), F("2028/same.md"), F("other.md"));

        _ = await Verify(new { r.Warnings, Routes = Routes(r) });
    }

    [Test]
    public async Task NullArguments_Throw()
    {
        _ = Assert.Throws<ArgumentNullException>(() => ContentIndexBuilder.Build(null!, []));
        _ = Assert.Throws<ArgumentNullException>(() => ContentIndexBuilder.Build(Pages(), null!));
        await Task.CompletedTask;
    }
}
