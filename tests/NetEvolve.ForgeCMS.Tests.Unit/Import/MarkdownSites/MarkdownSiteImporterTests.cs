namespace NetEvolve.ForgeCMS.Tests.Unit.Import.MarkdownSites;

using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Import.Markdown;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

public sealed class MarkdownSiteImporterTests
{
    private static object Project(ImportReport report, RecordingSink sink) =>
        new
        {
            Items = report.Items.Select(i => $"{i.Status} {i.Path}"),
            Problems = report.Problems.Select(p => $"{p.Severity} [{p.Path}] {p.Message}"),
            Content = sink.Written.Select(i => new
            {
                i.Path,
                i.Collection,
                i.Title,
                Date = i.Date?.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                i.Draft,
                i.Order,
                Metadata = i.Metadata.Select(m =>
                    $"{m.Key}={(m.Value is List<object?> list ? string.Join('|', list) : m.Value)}"
                ),
                i.Body,
            }),
        };

    [Test]
    public async Task Import_JekyllFixtureSite_YieldsTheExpectedItemsAndReport(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            (
                "_posts/2024-03-05-hello-world.md",
                "---\ntitle: Hello World\ntags: [alpha, beta]\ncategories: news updates\nlayout: post\ncustom: yes\n---\nFirst line.\n\n{% highlight ruby %}\nputs 1\n{% endhighlight %}\n"
            ),
            ("_posts/2024-04-01-no-title.md", "Just a body.\n"),
            ("_posts/2024-05-01-hidden.md", "---\ntitle: Hidden\npublished: false\n---\nx\n"),
            ("_posts/2024-06-01-broken.md", "---\ntitle: [unclosed\n---\nx\n"),
            ("_drafts/work-in-progress.md", "---\ntitle: Work in progress\n---\nSoon.\n"),
            ("_pages/about.md", "---\ntitle: About\nslug: about-us\n---\nAbout text.\n"),
            ("index.md", "---\ntitle: Home\n---\nWelcome.\n"),
            ("README.md", "# Readme\n"),
            ("assets/logo.png", "not really a picture"),
            ("_layouts/default.html", "<html></html>")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Verify(Project(report, sink)).UseMethodName("Jekyll");
    }

    [Test]
    public async Task Import_HugoFixtureSite_YieldsTheExpectedItemsAndReport(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            (
                "my-site/content/blog/first.md",
                "---\ntitle: First post\ndate: 2024-02-10T08:30:00Z\ndraft: true\nweight: 3\nslug: the-first\ntags:\n  - one\n  - two\n---\nIntro.\n\n{{< youtube abc123 >}}\n\nText {{% note %}}inline{{% /note %}} end.\n"
            ),
            ("my-site/content/blog/_index.md", "---\ntitle: Blog\n---\nAll posts.\n"),
            ("my-site/content/blog/bundle/index.md", "---\ntitle: Bundle\n---\nBundle body.\n"),
            ("my-site/content/blog/bundle/pic.png", "binary"),
            ("my-site/content/about.md", "---\ntitle: About\n---\nAbout.\n"),
            ("my-site/content/docs/guide/setup.md", "---\ntitle: Setup\n---\nSteps.\n"),
            ("my-site/content/docs/toml.md", "+++\ntitle = \"Toml\"\n+++\nbody\n"),
            ("my-site/config.toml", "baseURL = \"https://example.invalid/\"")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Verify(Project(report, sink)).UseMethodName("Hugo");
    }

    [Test]
    public async Task Import_ShortcodesAndLiquid_AreReportedWithFileAndLine_AndKeptVerbatim(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("content/p/a.md", "---\ntitle: A\n---\nline\n{{< x >}} and {{% y %}}\n{% z %}\n")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        var warnings = report.Problems.Where(p => p.Severity == ImportProblemSeverity.Warning).ToArray();
        _ = await Assert.That(warnings.Length).IsEqualTo(3);
        _ = await Assert.That(warnings[0].Message).Contains("content/p/a.md").And.Contains("line 5");
        _ = await Assert.That(warnings[2].Message).Contains("line 6");
        _ = await Assert.That(warnings.All(w => w.Path == "p/a.md")).IsTrue();
        _ = await Assert.That(sink.Written[0].Body).Contains("{{< x >}} and {{% y %}}").And.Contains("{% z %}");
    }

    [Test]
    [Arguments("../evil/content/a.md")]
    [Arguments("content/../../evil.md")]
    [Arguments("/etc/content/a.md")]
    [Arguments("C:/content/a.md")]
    [Arguments("content\\..\\x.md")]
    public async Task Import_UnsafeEntryName_IsRejectedAndTheRestImports(string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip((name, "bad"), ("content/ok.md", "---\ntitle: Ok\n---\nok\n"));

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(sink.Written.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["pages/ok.md"]);
        _ = await Assert.That(report.Problems.Any(p => p.Severity == ImportProblemSeverity.Error)).IsTrue();
    }

    [Test]
    [Arguments("content/a:b.md")]
    [Arguments("content/./a.md")]
    [Arguments("content//a.md")]
    [Arguments("content/a\tb.md")]
    public async Task Import_NameTheSharedCheckRefuses_IsRejected(string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip((name, "bad"), ("content/ok.md", "---\ntitle: Ok\n---\nok\n"));

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(sink.Written.Select(i => i.Path.Value).ToArray()).IsEquivalentTo(["pages/ok.md"]);
        _ = await Assert.That(report.Problems.Any(p => p.Severity == ImportProblemSeverity.Error)).IsTrue();
    }

    [Test]
    public async Task Import_TooManyEntries_IsRejectedBeforeAnythingIsRead(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(("content/a.md", "a"), ("content/b.md", "b"), ("content/c.md", "c"));

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(
            zip,
            ct,
            new MarkdownSiteImporter(new MarkdownImportLimits(MaxEntries: 2))
        );

        _ = await Assert.That(sink.Written.Count).IsEqualTo(0);
        _ = await Assert.That(report.Problems.Single().Severity).IsEqualTo(ImportProblemSeverity.Error);
    }

    [Test]
    public async Task Import_TotalSizeOverTheCap_IsRejected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("content/a.md", new string('a', 600)),
            ("content/b.md", new string('b', 600))
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(
            zip,
            ct,
            new MarkdownSiteImporter(new MarkdownImportLimits(MaxTotalBytes: 1000))
        );

        _ = await Assert.That(sink.Written.Count).IsEqualTo(0);
        _ = await Assert.That(report.Problems.Single().Severity).IsEqualTo(ImportProblemSeverity.Error);
    }

    [Test]
    public async Task Import_EntryOverTheCap_FailsOnlyThatEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("content/big.md", new string('a', 600)),
            ("content/small.md", "---\ntitle: Small\n---\nx")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(
            zip,
            ct,
            new MarkdownSiteImporter(new MarkdownImportLimits(MaxEntryBytes: 500))
        );

        _ = await Assert.That(report.Failed).IsEqualTo(1);
        _ = await Assert.That(sink.Written.Select(i => i.Title).ToArray()).IsEquivalentTo(["Small"]);
    }

    [Test]
    public async Task Import_NotAZip_ReportsAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("this is not a zip file at all"));

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(source, ct);

        _ = await Assert.That(sink.Written.Count).IsEqualTo(0);
        _ = await Assert.That(report.Problems.Single().Severity).IsEqualTo(ImportProblemSeverity.Error);
    }

    [Test]
    public async Task Import_YamlAliasBomb_FailsTheFileAndContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var bomb = new StringBuilder("---\na: &a [x, x, x, x, x, x, x, x, x, x]\n");
        var previous = 'a';
        foreach (var next in "bcdefghij")
        {
            _ = bomb.Append(next).Append(": &").Append(next).Append(" [");
            _ = bomb.Append(string.Join(", ", Enumerable.Repeat("*" + previous, 10))).Append("]\n");
            previous = next;
        }

        _ = bomb.Append("---\nbody\n");
        using var zip = MarkdownSiteBuilder.Zip(("content/s/bomb.md", bomb.ToString()), ("content/s/ok.md", "ok"));

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(report.Failed).IsEqualTo(1);
        _ = await Assert.That(sink.Written.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Import_WithoutFrontMatterDateOrTitle_UsesTheFileName(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(("_posts/2024-04-01-some-post-title.md", "Body"));

        var (_, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        var item = sink.Written.Single();
        _ = await Assert.That(item.Title).IsEqualTo("Some post title");
        _ = await Assert.That(item.Date).IsEqualTo(new DateTimeOffset(2024, 4, 1, 0, 0, 0, TimeSpan.Zero));
        _ = await Assert.That(item.Path.Value).IsEqualTo("posts/some-post-title.md");
    }

    [Test]
    public async Task Run_ThroughTheService_DryRunWritesNothing_AndRealRunWrites(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        var service = new ImportService(store, [new MarkdownSiteImporter()], ImportValidators.Default);
        var files = new[]
        {
            ("content/blog/a.md", "---\ntitle: A\n---\nx"),
            ("content/blog/b.md", "---\ntitle: B\n---\ny"),
        };

        using var dryZip = MarkdownSiteBuilder.Zip(files);
        var dry = await service.RunAsync("markdown", dryZip, "site.zip", null, true, null, ct);
        _ = await Assert.That(await store.GetAsync(new ContentPath("blog/a.md"), ct)).IsNull();

        using var realZip = MarkdownSiteBuilder.Zip(files);
        var real = await service.RunAsync("markdown", realZip, "site.zip", null, false, null, ct);

        _ = await Assert.That(dry.Created).IsEqualTo(2);
        _ = await Assert.That(real.Created).IsEqualTo(2);
        _ = await Assert.That(await store.GetAsync(new ContentPath("blog/a.md"), ct)).IsNotNull();
    }

    [Test]
    public async Task Import_JekyllCollectionsAndNestedFolders_MapToCollectionsAndPaths(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("_recipes/soup.md", "---\ntitle: Soup\ndate: not a date\ndraft: maybe\n---\nx"),
            ("news/_posts/2024-01-02-update.md", "x"),
            ("notes/2024-misc.md", "x"),
            ("docs/intro/index.md", "x"),
            (".github/notes.md", "x"),
            ("_includes/part.md", "x"),
            ("_posts/draft-without-date.md", "x"),
            ("_posts/2024-01-02-.md", "x"),
            ("_posts/bad.md", "\uFEFF---\ntitle: Bad\n")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert
            .That(sink.Written.Select(i => i.Path.Value).Order().ToArray())
            .IsEquivalentTo([
                "pages/docs/intro/index.md",
                "pages/notes/2024-misc.md",
                "posts/2024-01-02.md",
                "posts/draft-without-date.md",
                "posts/update.md",
                "recipes/soup.md",
            ]);
        _ = await Assert.That(sink.Written.Single(i => i.Title == "Soup").Date).IsNull();
        _ = await Assert.That(report.Failed).IsEqualTo(1);
    }

    [Test]
    public async Task Import_Cancelled_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(("content/a.md", "a"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await new MarkdownSiteImporter().ImportAsync(
                new ImportRequest
                {
                    Source = zip,
                    SourceName = "x.zip",
                    Sink = new RecordingSink(),
                },
                null,
                cts.Token
            )
        );
    }

    [Test]
    public async Task AddMarkdownImport_RegistersTheImporter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();

        _ = new TestBuilder(services).AddMarkdownImport();

        using var provider = services.BuildServiceProvider();
        var importer = provider.GetServices<IContentImporter>().Single();
        _ = await Assert.That(importer.Id).IsEqualTo("markdown");
        _ = await Assert.That(importer.Extensions.Single()).IsEqualTo(".zip");
    }

    private sealed class TestBuilder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services => services;
    }
}
