namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;
using NetEvolve.ForgeCMS.Theming;

/// <summary>Imported items are searchable without a restart. The flat-file watcher is off: it would not see a difference.</summary>
public class SearchImportTests
{
    private sealed class Importer : IContentImporter
    {
        public string Id => "synthetic";

        public string NameKey => "Synthetic";

        public IReadOnlyCollection<string> Extensions => [".zip"];

        public async ValueTask<ImportReport> ImportAsync(
            ImportRequest request,
            IProgress<ImportProgress>? progress,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            _ = await request.Sink.WriteAsync(
                new ContentItem
                {
                    Id = ContentId.New(),
                    Collection = "docs",
                    Path = new ContentPath("docs/imported.md"),
                    Title = "Imported",
                    Body = "a needle in the imported body",
                },
                ct
            );
            return request.Sink.CreateReport();
        }
    }

    [Test]
    [Timeout(60_000)]
    public async Task ImportedItemIsFoundBySearch(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var files = new FlatFileFixture();
        files.Write("docs/old.md", "---\ntitle: Old\n---\nhaystack\n");
        var builder = WebApplication.CreateBuilder();
        _ = builder.WebHost.UseTestServer();
        _ = builder.Services.AddSingleton<IContentImporter>(new Importer());
        _ = builder.Logging.ClearProviders();
        _ = builder
            .Services.AddForgeCms()
            .UseTempAuditDirectory()
            .AddForgeCmsTheme<TestTheme>()
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = files.Root;
                o.WatchForChanges = false;
            });
        await using var app = builder.Build();
        _ = app.MapForgeCms();
        await app.StartAsync(ct);
        var index = app.Services.GetRequiredService<ISearchIndex>();
        // The first build is done before the import, so that the import alone can bring the new item in.
        await WaitForHitAsync(index, "haystack", ct);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            _ = await scope
                .ServiceProvider.GetRequiredService<IImportService>()
                .RunAsync("synthetic", new MemoryStream(), "a.zip", null, false, null, ct);
        }

        await WaitForHitAsync(index, "needle", ct);
    }

    private static async Task WaitForHitAsync(ISearchIndex index, string term, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = SearchQuery.TryCreate(term, 1, 10, out var query, out _);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while ((await index.SearchAsync(query!, timeout.Token)).TotalCount == 0)
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
