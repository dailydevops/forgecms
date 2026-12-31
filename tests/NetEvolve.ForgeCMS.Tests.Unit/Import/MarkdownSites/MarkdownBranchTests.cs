namespace NetEvolve.ForgeCMS.Tests.Unit.Import.MarkdownSites;

using System.IO.Compression;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Import.Markdown;

public sealed class MarkdownBranchTests
{
    private static async Task<MemoryStream> RawZipAsync(
        CancellationToken ct,
        params (string Name, byte[]? Content)[] files
    )
    {
        ct.ThrowIfCancellationRequested();
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                var entry = zip.CreateEntry(name);
                if (content is null)
                {
                    continue;
                }

                var writer = await entry.OpenAsync(ct);
                await using (writer)
                {
                    await writer.WriteAsync(content, ct);
                }
            }
        }

        stream.Position = 0;
        return stream;
    }

    [Test]
    public async Task FrontMatter_WithoutFence_KeepsTheWholeTextAsBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var front = FrontMatter.Parse("\uFEFFjust text\n---\nmore");

        _ = await Assert.That(front.Values.Count).IsEqualTo(0);
        _ = await Assert.That(front.Body).IsEqualTo("just text\n---\nmore");
        _ = await Assert.That(front.BodyStartLine).IsEqualTo(1);
    }

    [Test]
    [Arguments("---\n---\nbody")]
    [Arguments("---\n   \n---\nbody")]
    [Arguments("---\n# only a comment\n---\nbody")]
    public async Task FrontMatter_EmptyBlock_YieldsNoValues(string text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var front = FrontMatter.Parse(text);

        _ = await Assert.That(front.Values.Count).IsEqualTo(0);
        _ = await Assert.That(front.Body).IsEqualTo("body");
    }

    [Test]
    public async Task FrontMatter_DotsCloserAndCrLf_AreAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var front = FrontMatter.Parse("---\r\ntitle: T\r\n...\r\nbody");

        _ = await Assert.That(front.Values["title"]).IsEqualTo("T");
        _ = await Assert.That(front.BodyStartLine).IsEqualTo(4);
    }

    [Test]
    public async Task FrontMatter_ScalarsListsAndMappings_AreConverted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var front = FrontMatter.Parse(
            "---\na: ~\nb: null\nc: 'null'\nm:\n  k: v\n  ? [x]\n  : dropped\nl: [a, [b]]\n'': empty\n? [x]\n: dropped\n---\n"
        );

        _ = await Assert.That(front.Values["a"]).IsNull();
        _ = await Assert.That(front.Values["b"]).IsNull();
        _ = await Assert.That(front.Values["c"]).IsEqualTo("null");
        var map = (Dictionary<string, object?>)front.Values["m"]!;
        _ = await Assert.That(map.Keys.Single()).IsEqualTo("k");
        _ = await Assert.That(((List<object?>)front.Values["l"]!).Count).IsEqualTo(2);
        _ = await Assert.That(front.Values.ContainsKey(string.Empty)).IsFalse();
        _ = await Assert.That(front.Values.Count).IsEqualTo(5);
    }

    [Test]
    [Arguments("---\ntitle: x\n", "not closed")]
    [Arguments("+++\r\ntitle = 'x'\r\n+++\r\n", "TOML")]
    [Arguments("---\na: [\n---\n", "not valid YAML")]
    [Arguments("---\n- a\n- b\n---\n", "not a mapping")]
    public async Task FrontMatter_Unusable_ThrowsFormatException(string text, string fragment, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var ex = Assert.Throws<FormatException>(() => FrontMatter.Parse(text));

        _ = await Assert.That(ex.Message).Contains(fragment);
    }

    [Test]
    public async Task FrontMatter_TooDeep_ThrowsFormatException(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var deep = "---\na: " + new string('[', 20) + new string(']', 20) + "\n---\n";

        var ex = Assert.Throws<FormatException>(() => FrontMatter.Parse(deep));

        _ = await Assert.That(ex.Message).Contains("too complex");
    }

    [Test]
    public async Task FrontMatter_TooManyNodes_ThrowsFormatException(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var wide = "---\na: [" + string.Join(',', Enumerable.Repeat("x", 2_100)) + "]\n---\n";

        var ex = Assert.Throws<FormatException>(() => FrontMatter.Parse(wide));

        _ = await Assert.That(ex.Message).Contains("too complex");
    }

    [Test]
    public async Task Import_InvalidUtf8_FailsOnlyThatEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var stream = await RawZipAsync(
            ct,
            ("content/bad.md", [0xC3, 0x28, 0xFF]),
            ("content/ok.md", Encoding.UTF8.GetBytes("ok"))
        );
        var (report, sink) = await MarkdownSiteBuilder.RunAsync(stream, ct);

        _ = await Assert.That(report.Failed).IsEqualTo(1);
        _ = await Assert.That(sink.Written.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Import_EmptyArchive_YieldsNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip();

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(sink.Written.Count).IsEqualTo(0);
        _ = await Assert.That(report.Problems.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Import_DirectoryEntries_AreSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var stream = await RawZipAsync(
            ct,
            ("content/", null),
            ("content/blog/", null),
            ("content/blog/a.md", Encoding.UTF8.GetBytes("a"))
        );
        var (report, sink) = await MarkdownSiteBuilder.RunAsync(stream, ct);

        _ = await Assert.That(sink.Written.Single().Path.Value).IsEqualTo("blog/a.md");
        _ = await Assert.That(report.Problems.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Import_JekyllSiteInAWrappingFolder_StripsTheFolder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("repo-main/_posts/2024-01-02-hello.md", "x"),
            ("repo-main/about.md", "x")
        );

        var (_, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert
            .That(sink.Written.Select(i => i.Path.Value).Order().ToArray())
            .IsEquivalentTo(["pages/about.md", "posts/hello.md"]);
    }

    [Test]
    public async Task Import_HugoFilesOutsideContent_AreNotImported_AndRootContentFilesBecomePages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("content/index.md", "x"),
            ("README.md", "x"),
            ("themes/t/doc.md", "x"),
            ("static/logo.png", "x")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(sink.Written.Single().Path.Value).IsEqualTo("pages/index.md");
        var infos = report.Problems.Where(p => p.Severity == ImportProblemSeverity.Info).ToArray();
        _ = await Assert.That(infos.Length).IsEqualTo(3);
        _ = await Assert
            .That(infos.Count(p => p.Message.Contains("not part of the site content", StringComparison.Ordinal)))
            .IsEqualTo(2);
        _ = await Assert
            .That(infos.Count(p => p.Message.Contains("only Markdown", StringComparison.Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task Import_IgnoredFields_AreNotedAndNotKeptInMetadata(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            (
                "content/p/a.md",
                "---\ntitle: A\nowner: me\nid: 7\nlayout: post\nweight: heavy\npublishDate: 2024-05-06\npublished: true\ntags: {a: b}\nextra: 1\n---\nx"
            )
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        var item = sink.Written.Single();
        _ = await Assert
            .That(report.Problems.Count(p => p.Message.Contains("is ignored", StringComparison.Ordinal)))
            .IsEqualTo(3);
        _ = await Assert.That(item.Metadata.Keys.Order().ToArray()).IsEquivalentTo(["extra", "publishDate", "tags"]);
        _ = await Assert.That(item.Order).IsNull();
        _ = await Assert.That(item.Draft).IsFalse();
        _ = await Assert.That(item.Date).IsEqualTo(new DateTimeOffset(2024, 5, 6, 0, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Import_DraftFlagsAndFolders_MarkTheItemAsDraft(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("content/p/a.md", "---\ndraft: true\n---\nx"),
            ("content/p/b.md", "---\npublished: false\n---\nx"),
            ("content/p/c.md", "---\ndraft: false\n---\nx")
        );

        var (_, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(sink.Written.Single(i => i.Path.Value == "p/a.md").Draft).IsTrue();
        _ = await Assert.That(sink.Written.Single(i => i.Path.Value == "p/b.md").Draft).IsTrue();
        _ = await Assert.That(sink.Written.Single(i => i.Path.Value == "p/c.md").Draft).IsFalse();
    }

    [Test]
    public async Task Import_NoUsableNameOrCollection_FailsTheFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("a/b.md", "---\nslug: '!!!'\n---\nx"),
            ("_/x.md", "x"),
            ("_posts/2024-99-99-odd.md", "x")
        );

        var (report, sink) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert.That(report.Failed).IsEqualTo(2);
        _ = await Assert.That(sink.Written.Single().Date).IsNull();
    }

    [Test]
    public async Task Import_LongUnsafeNameAndShortcode_AreCappedInMessages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var zip = MarkdownSiteBuilder.Zip(
            ("../" + new string('a', 300) + ".md", "x"),
            ("content/p/a.md", "{{< " + new string('y', 100) + " >}}")
        );

        var (report, _) = await MarkdownSiteBuilder.RunAsync(zip, ct);

        _ = await Assert
            .That(
                report.Problems.Count(p =>
                    p.Message.EndsWith("...' has an unsafe name and is rejected.", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
        _ = await Assert
            .That(report.Problems.Count(p => p.Message.Contains("...", StringComparison.Ordinal)))
            .IsEqualTo(2);
    }

    [Test]
    public async Task Importer_NullRequest_Throws_AndMetadataIsExposed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new MarkdownSiteImporter();

        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await importer.ImportAsync(null!, null, ct));
        _ = await Assert.That(importer.NameKey).IsEqualTo("Import.Markdown");
    }
}
