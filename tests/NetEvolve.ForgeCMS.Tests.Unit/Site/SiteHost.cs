namespace NetEvolve.ForgeCMS.Tests.Unit.Site;

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Storage;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

/// <summary>ForgeCMS on a test server with the default theme and in-memory stores.</summary>
internal sealed class SiteHost : IAsyncDisposable
{
    internal static readonly DateTimeOffset Day = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string _work;

    private SiteHost(WebApplication app, InMemoryAssetStore assets, string work)
    {
        App = app;
        Assets = assets;
        _work = work;
        Output = System.IO.Path.Combine(work, "out");
    }

    internal WebApplication App { get; }

    internal InMemoryAssetStore Assets { get; }

    internal string Output { get; }

    internal IServiceProvider Services => App.Services;

    internal static IReadOnlyList<Seed> Pages { get; } =
    [
        new("pages/index.md", "Welcome", "Start page body"),
        new("pages/about.md", "About us", "Hello **world**."),
        new("pages/secret.md", "Secret", "classified", new() { ["draft"] = true }),
        new(
            "posts/first.md",
            "First post",
            "Body of the first post",
            new()
            {
                ["summary"] = "Summary one",
                ["tags"] = new[] { "DotNet" },
                ["categories"] = new[] { "News" },
            },
            Day.AddDays(1)
        ),
        new("posts/second.md", "Second post", "Body two", new() { ["tags"] = new[] { "DotNet" } }, Day.AddDays(2)),
        new("posts/third.md", "Third post", "Body three", null, Day.AddDays(3)),
        new("posts/hidden.md", "Hidden post", "classified", new() { ["draft"] = true }, Day.AddDays(4)),
    ];

    internal static async Task<SiteHost> StartAsync(
        IReadOnlyList<Seed>? pages = null,
        Action<IForgeCmsBuilder>? configure = null,
        Func<SiteConfiguration, SiteConfiguration>? site = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        pages ??= Pages;
        var collections = new[]
        {
            new CollectionDefinition(
                "pages",
                "pages",
                new UrlPattern("/{path}"),
                null,
                "PageLayout",
                ListingPlaces.Footer
            ),
            new CollectionDefinition(
                "posts",
                "posts",
                new UrlPattern("/posts/{slug}"),
                new ContentSort(ContentSortField.Date, SortDirection.Descending),
                "PostLayout",
                ListingPlaces.Header,
                2,
                PagingStyle.Path,
                "page"
            ),
        };
        var configuration = new SiteConfiguration(
            "Synthetic Site",
            new Uri("https://example.test/"),
            collections,
            null,
            "en"
        );
        configuration = site?.Invoke(configuration) ?? configuration;

        var store = new InMemoryContentStore(["posts"]);
        var index = new InMemoryContentRouteIndex(
            collections.Select(c => new RouteSeedSource(c.Name, c.Folder, c.UrlPattern.Value)),
            pages.Select(p => new RouteSeedFile(p.Path, FrontMatter(p), p.Body)),
            null,
            configuration.Language,
            configuration.IsMultilingual ? configuration.Languages : null
        );
        foreach (var p in pages)
        {
            _ = await store.SaveAsync(
                new ContentItem
                {
                    Id = new ContentId(Guid.Parse((string)FrontMatter(p)["id"]!)),
                    Collection = p.Path.Split('/')[0],
                    Path = new ContentPath(p.Path),
                    Language = LanguageOf(p.Path, configuration),
                    Title = p.Title,
                    Date = p.Date,
                    Draft = p.Meta?.GetValueOrDefault("draft") is true,
                    Body = p.Body,
                    Metadata = FrontMatter(p),
                },
                null,
                ct
            );
        }

        var work = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "forgecms-site-" + Guid.NewGuid().ToString("N")
        );
        var webRoot = System.IO.Path.Combine(work, "wwwroot");
        _ = Directory.CreateDirectory(webRoot);
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = "Production", WebRootPath = webRoot }
        );
        _ = builder.WebHost.UseTestServer();
        _ = builder.Logging.ClearProviders();
        var assets = new InMemoryAssetStore();
        _ = builder
            .Services.AddSingleton<IContentStore>(store)
            .AddSingleton<IAssetStore>(assets)
            .AddSingleton<IContentRouteIndex>(index)
            .AddSingleton<ISiteConfigurationProvider>(new Provider(configuration))
            .AddSingleton<IProtectedDirectoryProvider>(new InMemoryProtectedDirectoryProvider());
        var forge = builder.Services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<DefaultTheme>();
        configure?.Invoke(forge);

        var app = builder.Build();
        _ = app.MapForgeCms();
        await app.StartAsync(ct);
        return new SiteHost(app, assets, work);
    }

    internal async Task<Reply> SendAsync(
        string method,
        string path,
        Action<HttpRequest>? request = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var split = path.Split('?', 2);
        var context = await App.GetTestServer()
            .SendAsync(
                c =>
                {
                    c.Request.Method = method;
                    c.Request.Path = new PathString(split[0]);
                    c.Request.QueryString = split.Length > 1 ? new QueryString("?" + split[1]) : QueryString.Empty;
                    request?.Invoke(c.Request);
                },
                ct
            );
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        return new Reply(context.Response.StatusCode, context.Response.Headers, await reader.ReadToEndAsync(ct));
    }

    internal Task<Reply> GetAsync(string path, CancellationToken ct = default) => SendAsync("GET", path, null, ct);

    internal Task<ExportResult> ExportAsync(bool overwrite = false, CancellationToken ct = default) =>
        App.ExportForgeCmsAsync(Output, overwrite, ct);

    internal string Read(string relative) => File.ReadAllText(System.IO.Path.Combine(Output, relative), Encoding.UTF8);

    internal string[] Files() =>
        [
            .. Directory
                .EnumerateFiles(Output, "*", SearchOption.AllDirectories)
                .Select(f => System.IO.Path.GetRelativePath(Output, f).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];

    public async ValueTask DisposeAsync()
    {
        await App.StopAsync();
        await App.DisposeAsync();
        Directory.Delete(_work, true);
    }

    // The file suffix names the language (about.de.md); the default language has none.
    private static string? LanguageOf(string path, SiteConfiguration site)
    {
        if (!site.IsMultilingual)
        {
            return null;
        }

        var suffix = System.IO.Path.GetExtension(System.IO.Path.GetFileNameWithoutExtension(path)).TrimStart('.');
        return site.Languages.FirstOrDefault(l => l.Prefix == suffix)?.Tag ?? site.Language;
    }

    private static Dictionary<string, object?> FrontMatter(Seed page)
    {
        var meta = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["title"] = page.Title,
            ["id"] = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(page.Path))[..16]).ToString(),
        };
        if (page.Date is { } date)
        {
            meta["date"] = date.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }

        foreach (var (key, value) in page.Meta ?? [])
        {
            meta[key] = value;
        }

        return meta;
    }

    private sealed class Provider(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = current;
    }
}
