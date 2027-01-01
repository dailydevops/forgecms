namespace NetEvolve.ForgeCMS.Tests.Unit.Import.WordPress;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Import.WordPress;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

/// <summary>WordPress attachments against the real flat-file asset store.</summary>
public sealed class WordPressFlatFileImportTests
{
    private const string Config = """
        site:
          title: Test Site
          baseUrl: https://example.org
        collections:
          - name: pages
            folder: pages
            urlPattern: /{path}
            defaultSlot: PageLayout
          - name: posts
            folder: posts
            urlPattern: /posts/{slug}
            defaultSlot: PostLayout
        """;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Test]
    public async Task Attachment_IsStoredBelowMedia_AndServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var site = await Site.StartAsync(ct);

        var report = await site.ImportAsync(
            WxrFixtures.Zip(WxrFixtures.Full(), ("uploads/2024/05/photo.png", Png)),
            false,
            ct
        );
        var response = await site.Client.GetAsync(new Uri("/media/uploads/2024/05/photo.png", UriKind.Relative), ct);

        _ = await Assert
            .That(report.Items.Single(i => i.Path == "media/uploads/2024/05/photo.png").Status)
            .IsEqualTo(ImportItemStatus.Created);
        _ = await Assert.That((int)response.StatusCode).IsEqualTo(200);
        _ = await Assert.That(response.Content.Headers.ContentType!.MediaType).IsEqualTo("image/png");
        _ = await Assert.That(await response.Content.ReadAsByteArrayAsync(ct)).IsEquivalentTo(Png);
    }

    [Test]
    public async Task DryRun_ReportsTheSameAsTheRealRun_ForFilesTheStoreRefuses(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var big = new byte[(10 * 1024 * 1024) + 1];
        const string Base = "https://example.invalid/wp-content/uploads/2024/";
        MemoryStream Package() =>
            WxrFixtures.Zip(
                WxrFixtures.Export(
                    WxrFixtures.Attachment(Base + "ok.png"),
                    WxrFixtures.Attachment(Base + ".hidden.png"),
                    WxrFixtures.Attachment(Base + ".dir/a.png"),
                    WxrFixtures.Attachment(Base + "big.png")
                ),
                ("uploads/2024/ok.png", Png),
                ("uploads/2024/.hidden.png", Png),
                ("uploads/2024/.dir/a.png", Png),
                ("uploads/2024/big.png", big)
            );
        await using var dry = await Site.StartAsync(ct);
        await using var real = await Site.StartAsync(ct);

        var planned = await dry.ImportAsync(Package(), true, ct);
        var done = await real.ImportAsync(Package(), false, ct);

        _ = await Assert.That(done.Items).IsEquivalentTo(planned.Items);
        _ = await Assert.That(done.Problems).IsEquivalentTo(planned.Problems);
        _ = await Assert
            .That(done.Items.Select(i => (i.Path, i.Status)).ToArray())
            .IsEquivalentTo([
                ("media/uploads/2024/ok.png", ImportItemStatus.Created),
                ("media/uploads/2024/big.png", ImportItemStatus.Failed),
            ]);
    }

    [Test]
    public async Task RejectedFiles_AreNotStored_InDryRunAndRealRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        const string Base = "https://example.invalid/wp-content/uploads/2024/";
        MemoryStream Package() =>
            WxrFixtures.Zip(
                WxrFixtures.Export(
                    WxrFixtures.Attachment(Base + "ok.png"),
                    WxrFixtures.Attachment(Base + "wrong.png"),
                    WxrFixtures.Attachment(Base + "flagged.png")
                ),
                ("uploads/2024/ok.png", Png),
                ("uploads/2024/wrong.png", "plain text"u8.ToArray()),
                ("uploads/2024/flagged.png", Png)
            );
        await using var dry = await Site.StartAsync(ct);
        await using var real = await Site.StartAsync(ct);

        var planned = await dry.ImportAsync(Package(), true, ct);
        var done = await real.ImportAsync(Package(), false, ct);

        _ = await Assert.That(done.Items).IsEquivalentTo(planned.Items);
        _ = await Assert.That(done.Problems).IsEquivalentTo(planned.Problems);
        _ = await Assert
            .That(done.Items.Select(i => (i.Path, i.Status)).ToArray())
            .IsEquivalentTo([
                ("media/uploads/2024/ok.png", ImportItemStatus.Created),
                ("media/uploads/2024/wrong.png", ImportItemStatus.Failed),
                ("media/uploads/2024/flagged.png", ImportItemStatus.Failed),
            ]);
        _ = await Assert
            .That(done.Problems.Select(p => p.Message))
            .Contains("The file was refused by the upload check (SignatureMismatch).");
        _ = await Assert
            .That(done.Problems.Select(p => p.Message))
            .Contains("The file was refused by the upload check (ScannerRejected).");
        foreach (var name in new[] { "wrong.png", "flagged.png" })
        {
            var response = await real.Client.GetAsync(new Uri($"/media/uploads/2024/{name}", UriKind.Relative), ct);
            _ = await Assert.That((int)response.StatusCode).IsEqualTo(404);
        }
    }

    // Rejects by name; the content is synthetic.
    private sealed class FlaggingScanner : IUploadScanner
    {
        public ValueTask<UploadScanResult> ScanAsync(
            AssetPath path,
            string contentType,
            Stream content,
            CancellationToken ct
        ) =>
            ValueTask.FromResult(
                path.Value.EndsWith("/flagged.png", StringComparison.Ordinal)
                    ? new UploadScanResult(false, "synthetic")
                    : new UploadScanResult(true)
            );
    }

    private sealed class Site(WebApplication app, string root) : IAsyncDisposable
    {
        public HttpClient Client { get; } = app.GetTestClient();

        public static async Task<Site> StartAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var root = Directory.CreateTempSubdirectory("forgecms-wp-").FullName;
            await File.WriteAllTextAsync(Path.Combine(root, "forgecms.yaml"), Config, ct);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root });
            _ = builder.WebHost.UseTestServer();
            _ = builder.Logging.ClearProviders();
            _ = builder
                .Services.AddForgeCms()
                .UseTempAuditDirectory()
                .AddFlatFileStore(o => o.ContentRoot = root)
                .AddImporter<WordPressImporter>()
                .AddForgeCmsTheme<DefaultTheme>();
            _ = builder.Services.AddSingleton<IUploadScanner>(new FlaggingScanner());
            var app = builder.Build();
            _ = app.MapForgeCms();
            await app.StartAsync(ct);
            return new Site(app, root);
        }

        public async Task<ImportReport> ImportAsync(Stream package, bool dryRun, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            using var scope = app.Services.CreateScope();
            await using (package)
            {
                return await scope
                    .ServiceProvider.GetRequiredService<IImportService>()
                    .RunAsync("wordpress", package, "export.zip", null, dryRun, null, ct);
            }
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
            Directory.Delete(root, true);
        }
    }
}
