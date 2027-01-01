namespace NetEvolve.ForgeCMS.Tests.Unit.Import.WordPress;

using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Import.WordPress;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

public sealed class WordPressImporterTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1];

    private static async Task<(ImportReport Report, InMemoryContentStore Content, IAssetStore Assets)> RunAsync(
        Stream source,
        string name,
        bool dryRun,
        CancellationToken ct,
        IAssetStore? assets = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var content = new InMemoryContentStore();
        assets ??= new InMemoryAssetStore();
        var service = new ImportService(content, [new WordPressImporter()], ImportValidators.Default, assets);
        await using (source)
        {
            return (await service.RunAsync("wordpress", source, name, null, dryRun, null, ct), content, assets);
        }
    }

    private static MemoryStream FullPackage() =>
        WxrFixtures.Zip(WxrFixtures.Full(), ("uploads/2024/05/photo.png", Png));

    [Test]
    public async Task Metadata_IsStable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new WordPressImporter();

        _ = await Assert.That(importer.Id).IsEqualTo("wordpress");
        _ = await Assert.That(importer.NameKey).IsEqualTo("Import.WordPress");
        _ = await Assert.That(importer.Extensions.ToArray()).IsEquivalentTo([".xml", ".zip"]);
    }

    [Test]
    public async Task FixtureExport_ImportsPostsPagesAndMedia(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (report, content, assets) = await RunAsync(FullPackage(), "export.zip", false, ct);

        _ = await Assert
            .That(report.Items.Select(i => (i.Path, i.Status)).ToArray())
            .IsEquivalentTo([
                ("posts/hello-world.md", ImportItemStatus.Created),
                ("pages/about.md", ImportItemStatus.Created),
                ("posts/work-in-progress.md", ImportItemStatus.Created),
                ("media/uploads/2024/05/photo.png", ImportItemStatus.Created),
            ]);
        var post = await content.GetAsync(new ContentPath("posts/hello-world.md"), ct);
        var draft = await content.GetAsync(new ContentPath("posts/work-in-progress.md"), ct);
        var asset = await assets.GetAsync(new AssetPath("media/uploads/2024/05/photo.png"), ct);
        _ = await Assert.That(post!.Draft).IsFalse();
        _ = await Assert.That(draft!.Draft).IsTrue();
        _ = await Assert.That(post.Date).IsEqualTo(new DateTimeOffset(2024, 5, 1, 10, 30, 0, TimeSpan.Zero));
        _ = await Assert.That(asset!.Info.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(asset.Info.Length).IsEqualTo(Png.Length);
        _ = await Verify(
            new
            {
                post.Collection,
                post.Title,
                post.Date,
                post.Draft,
                post.Metadata,
                post.Body,
                Problems = report.Problems.Select(p => $"{p.Severity}: {p.Message} [{p.Path}]"),
            }
        );
    }

    [Test]
    public async Task Content_DropsScriptsFramesAndUnsafeLinks_WithNotes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (report, content, _) = await RunAsync(FullPackage(), "export.zip", false, ct);
        var body = (await content.GetAsync(new ContentPath("posts/hello-world.md"), ct))!.Body;

        _ = await Assert.That(body).DoesNotContain("alert");
        _ = await Assert.That(body).DoesNotContain("<script");
        _ = await Assert.That(body).DoesNotContain("<iframe");
        _ = await Assert.That(body).DoesNotContain("javascript:");
        _ = await Assert.That(body).Contains("**bold**");
        _ = await Assert
            .That(report.Problems.Select(p => p.Message))
            .Contains("The tag <script> was dropped from the content.");
        _ = await Assert
            .That(report.Problems.Select(p => p.Message))
            .Contains("The tag <iframe> was dropped from the content.");
    }

    [Test]
    public async Task Taxonomies_AndAuthorDisplayName_AreFrontMatter_WithoutEmail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (_, content, _) = await RunAsync(FullPackage(), "export.zip", false, ct);
        var post = (await content.GetAsync(new ContentPath("posts/hello-world.md"), ct))!;

        _ = await Assert.That((string[])post.Metadata["categories"]!).IsEquivalentTo(["News"]);
        _ = await Assert.That((string[])post.Metadata["tags"]!).IsEquivalentTo(["dotnet"]);
        _ = await Assert.That(post.Metadata["author"]).IsEqualTo("Jane Doe");
        _ = await Assert.That(post.Metadata.Values.Select(v => v?.ToString())).DoesNotContain("jdoe@example.invalid");
    }

    [Test]
    public async Task NonPublished_AreDrafts_WithWarning_AndOtherTypesAreReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var xml = WxrFixtures.Export(
            WxrFixtures.Item("post", "pending", "p1", "Pending"),
            WxrFixtures.Item("post", "private", "p2", "Private"),
            WxrFixtures.Item("post", "trash", "p3", "Trashed"),
            WxrFixtures.Item("nav_menu_item", "publish", "m1", "Menu 1"),
            WxrFixtures.Item("nav_menu_item", "publish", "m2", "Menu 2")
        );
        var (report, content, _) = await RunAsync(WxrFixtures.Bytes(xml), "e.xml", false, ct);

        _ = await Assert.That(report.Created).IsEqualTo(2);
        _ = await Assert.That((await content.GetAsync(new ContentPath("posts/p2.md"), ct))!.Draft).IsTrue();
        _ = await Assert
            .That(report.Problems.Count(p => p.Message.Contains("draft", StringComparison.Ordinal)))
            .IsEqualTo(2);
        _ = await Assert
            .That(report.Problems.Count(p => p.Message.Contains("'nav_menu_item'", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert
            .That(report.Problems.Count(p => p.Message.Contains("'trash'", StringComparison.Ordinal)))
            .IsEqualTo(1);
    }

    [Test]
    [Arguments("../../etc/passwd")]
    [Arguments("a/b")]
    [Arguments("a\\b")]
    [Arguments("..")]
    public async Task Slug_WithTraversal_IsRejected(string slug, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var xml = WxrFixtures.Export(WxrFixtures.Item("post", "publish", slug, "Evil"));
        var (report, content, _) = await RunAsync(WxrFixtures.Bytes(xml), "e.xml", false, ct);

        _ = await Assert.That(report.Failed).IsEqualTo(1);
        _ = await Assert.That(report.Created).IsEqualTo(0);
        _ = await Assert.That((await content.QueryAsync(new ContentQuery("posts", 100), ct)).TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Slug_IsSanitized_AndFallsBackToTitleAndId(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var xml = WxrFixtures.Export(
            WxrFixtures.Item("post", "publish", "Caf%C3%A9 & Bar!", "T1"),
            WxrFixtures.Item("post", "publish", "", "Title Only"),
            WxrFixtures.Item("post", "publish", "", "")
        );
        var (report, _, _) = await RunAsync(WxrFixtures.Bytes(xml), "e.xml", false, ct);

        _ = await Assert
            .That(report.Items.Select(i => i.Path).ToArray())
            .IsEquivalentTo(["posts/caf-c3-a9-bar.md", "posts/title-only.md", "posts/item-7.md"]);
    }

    [Test]
    public async Task DryRun_WritesNothing_AndReportsTheSame(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dry = await RunAsync(FullPackage(), "export.zip", true, ct);
        var real = await RunAsync(FullPackage(), "export.zip", false, ct);

        _ = await Assert.That(dry.Report.DryRun).IsTrue();
        _ = await Assert.That(dry.Report.Items).IsEquivalentTo(real.Report.Items);
        _ = await Assert
            .That((await dry.Content.QueryAsync(new ContentQuery("posts", 100), ct)).TotalCount)
            .IsEqualTo(0);
        _ = await Assert.That(await dry.Assets.GetAsync(new AssetPath("media/uploads/2024/05/photo.png"), ct)).IsNull();
    }

    [Test]
    public async Task BareXml_ReportsMediaNotIncluded_AndNeverDownloads(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (report, _, assets) = await RunAsync(WxrFixtures.Bytes(WxrFixtures.Full()), "e.xml", false, ct);

        _ = await Assert
            .That(report.Problems.Select(p => p.Message))
            .Contains("Media not included: https://example.invalid/wp-content/uploads/2024/05/photo.png");
        _ = await Assert
            .That(report.Problems.Select(p => p.Message))
            .Contains("Media not included: https://example.invalid/wp-content/uploads/2024/05/missing.png");
        _ = await Assert
            .That(report.Items.Any(i => i.Path.StartsWith("media/uploads/", StringComparison.Ordinal)))
            .IsFalse();
        _ = await Assert.That((await assets.ListAsync(new AssetQuery(100), ct)).TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Attachments_WithUnusableAddressPathOrType_AreWarnings(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var xml = WxrFixtures.Export(
            WxrFixtures.Attachment("not a url"),
            WxrFixtures.Attachment("ftp://example.invalid/a.png"),
            WxrFixtures.Attachment("https://example.invalid/wp-content/uploads/2024/a%20b.png"),
            WxrFixtures.Attachment("https://example.invalid/wp-content/uploads/2024/vector.svg")
        );
        var (report, _, _) = await RunAsync(WxrFixtures.Bytes(xml), "e.xml", false, ct);

        _ = await Assert.That(report.Problems.Count(p => p.Severity == ImportProblemSeverity.Warning)).IsEqualTo(4);
        _ = await Assert.That(report.Items).IsEmpty();
    }

    [Test]
    public async Task ExistingAsset_IsNotOverwritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        _ = await assets.SaveAsync(
            new AssetPath("media/uploads/2024/05/photo.png"),
            new MemoryStream([9]),
            "image/png",
            null,
            ct
        );
        var (report, _, _) = await RunAsync(FullPackage(), "export.zip", false, ct, assets);
        var asset = await assets.GetAsync(new AssetPath("media/uploads/2024/05/photo.png"), ct);

        _ = await Assert
            .That(report.Items.Single(i => i.Path.StartsWith("media/uploads/", StringComparison.Ordinal)).Status)
            .IsEqualTo(ImportItemStatus.Skipped);
        _ = await Assert.That(asset!.Info.Length).IsEqualTo(1);
    }

    [Test]
    public async Task WithoutAssetStore_MediaIsSkippedWithWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var service = new ImportService(
            new InMemoryContentStore(),
            [new WordPressImporter()],
            ImportValidators.Default
        );
        await using var source = FullPackage();
        var report = await service.RunAsync("wordpress", source, "export.zip", null, false, null, ct);

        _ = await Assert
            .That(report.Problems.Select(p => p.Message))
            .Contains("No asset store is configured; the file is not imported.");
    }

    [Test]
    public async Task DuplicateAttachment_IsImportedOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var url = "https://example.invalid/wp-content/uploads/2024/05/photo.png";
        var package = WxrFixtures.Zip(
            WxrFixtures.Export(WxrFixtures.Attachment(url), WxrFixtures.Attachment(url)),
            ("wp-content/uploads/2024/05/photo.png", Png)
        );
        var (report, _, _) = await RunAsync(package, "export.zip", false, ct);

        _ = await Assert.That(report.Created).IsEqualTo(1);
        _ = await Assert.That(report.Skipped).IsEqualTo(1);
    }

    [Test]
    public async Task AssetStoreFailure_AndConflict_AreReportedWithoutDetails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var error in new Exception[] { new InvalidOperationException("secret"), new AssetConflictException() })
        {
            var (report, _, _) = await RunAsync(FullPackage(), "export.zip", false, ct, new ThrowingAssetStore(error));
            var item = report.Items.Single(i => i.Path.StartsWith("media/uploads/", StringComparison.Ordinal));

            _ = await Assert
                .That(item.Status)
                .IsEqualTo(error is AssetConflictException ? ImportItemStatus.Skipped : ImportItemStatus.Failed);
            _ = await Assert
                .That(report.Problems.Any(p => p.Message.Contains("secret", StringComparison.Ordinal)))
                .IsFalse();
        }
    }

    [Test]
    public async Task MaliciousEntity_IsRejected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var xml in new[] { WxrFixtures.BillionLaughs(), WxrFixtures.Xxe() })
        {
            var (report, content, _) = await RunAsync(WxrFixtures.Bytes(xml), "e.xml", false, ct);

            _ = await Assert.That(report.Items).IsEmpty();
            _ = await Assert.That(report.Problems.Count).IsEqualTo(1);
            _ = await Assert.That(report.Problems[0].Severity).IsEqualTo(ImportProblemSeverity.Error);
            _ = await Assert.That(report.Problems[0].Message).StartsWith("The export was rejected");
            _ = await Assert
                .That((await content.QueryAsync(new ContentQuery("posts", 100), ct)).TotalCount)
                .IsEqualTo(0);
        }
    }

    [Test]
    public async Task MaliciousEntity_InsideZip_IsRejected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (report, _, _) = await RunAsync(WxrFixtures.Zip(WxrFixtures.Xxe()), "e.zip", false, ct);

        _ = await Assert.That(report.Problems.Single().Message).StartsWith("The export was rejected");
    }

    [Test]
    public async Task DeeplyNestedAndMalformedAndForeignXml_AreRejected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var deep =
            "<rss><channel>"
            + string.Concat(Enumerable.Repeat("<a>", 100))
            + string.Concat(Enumerable.Repeat("</a>", 100))
            + "</channel></rss>";
        foreach (
            var xml in new[] { deep, "<rss><channel><item>", "<html/>", "not xml at all", "<rss version=\"2.0\"/>" }
        )
        {
            var (report, _, _) = await RunAsync(WxrFixtures.Bytes(xml), "e.xml", false, ct);

            _ = await Assert.That(report.Items).IsEmpty();
            _ = await Assert.That(report.Problems.Single().Message).StartsWith("The export was rejected");
        }
    }

    [Test]
    public async Task BadPackages_AreRejected(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var noXml = new MemoryStream();
        await using (var zip = new ZipArchive(noXml, ZipArchiveMode.Create, leaveOpen: true))
        {
            await using var entry = await zip.CreateEntry("readme.txt").OpenAsync(ct);
            await entry.WriteAsync("x"u8.ToArray(), ct);
        }

        noXml.Position = 0;
        var tooMany = new MemoryStream();
        using (var zip = new ZipArchive(tooMany, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var i = 0; i <= WordPressSource.MaxEntries; i++)
            {
                _ = zip.CreateEntry($"uploads/{i}.txt");
            }
        }

        tooMany.Position = 0;
        var truncated = new MemoryStream([.. FullPackage().ToArray().Take(40)]);
        foreach (var package in new[] { noXml, tooMany, truncated })
        {
            var (report, _, _) = await RunAsync(package, "e.zip", false, ct);

            _ = await Assert.That(report.Items).IsEmpty();
            _ = await Assert.That(report.Problems.Single().Severity).IsEqualTo(ImportProblemSeverity.Error);
        }
    }

    [Test]
    public async Task OversizedUpload_IsFailed_AndUnsafeEntriesAreIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var big = new byte[WordPressSource.MaxAssetBytes + 1];
        var package = WxrFixtures.Zip(
            WxrFixtures.Export(WxrFixtures.Attachment("https://example.invalid/wp-content/uploads/2024/big.png")),
            ("uploads/2024/big.png", big),
            ("uploads/../evil.png", Png),
            ("/abs.png", Png),
            ("uploads\\win.png", Png)
        );
        var (report, _, assets) = await RunAsync(package, "e.zip", false, ct);

        _ = await Assert.That(report.Failed).IsEqualTo(1);
        _ = await Assert
            .That(report.Problems.Any(p => p.Message.StartsWith("3 package entries", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert.That((await assets.ListAsync(new AssetQuery(100), ct)).TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Cancellation_IsHonored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            _ = await RunAsync(FullPackage(), "export.zip", false, cts.Token)
        );
    }

    [Test]
    public async Task AddImporter_RegistersTheImporter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging().AddSingleton<IContentStore>(new InMemoryContentStore());
        _ = services.AddForgeCms().AddImporter<WordPressImporter>();
        await using var provider = services.BuildServiceProvider(true);
        using var scope = provider.CreateScope();

        _ = await Assert
            .That(scope.ServiceProvider.GetRequiredService<IImportService>().GetImporters().Select(i => i.Id))
            .Contains("wordpress");
    }

    private sealed class ThrowingAssetStore(Exception error) : IAssetStore
    {
        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) =>
            ValueTask.FromResult<AssetHandle?>(null);

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
            throw new NotSupportedException();

        public ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        ) => throw error;

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
