namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticAssets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

/// <summary>
/// Theme assets come from stand-in endpoints that carry a <see cref="StaticAssetDescriptor"/>, exactly the metadata
/// <c>MapStaticAssets()</c> puts on its endpoints; no real manifest is involved.
/// </summary>
public class ThemeAssetExportTests
{
    private static readonly byte[] Css = Encoding.UTF8.GetBytes("body{color:#123}");

    private sealed class StandIn(params Endpoint[] endpoints) : EndpointDataSource
    {
        public override IReadOnlyList<Endpoint> Endpoints => endpoints;

        public override IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }

    private sealed class Throwing : EndpointDataSource
    {
        public override IReadOnlyList<Endpoint> Endpoints => throw new InvalidOperationException("secret detail");

        public override IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }

    private static Endpoint Asset(
        string route,
        RequestDelegate? handler = null,
        IReadOnlyList<StaticAssetSelector>? selectors = null,
        IReadOnlyList<StaticAssetResponseHeader>? headers = null,
        IReadOnlyList<StaticAssetProperty>? properties = null
    ) =>
        new(
            handler,
            new EndpointMetadataCollection(
                new StaticAssetDescriptor
                {
                    Route = route,
                    AssetPath = route,
                    Selectors = selectors ?? [],
                    ResponseHeaders = headers ?? [],
                    Properties = properties ?? [],
                }
            ),
            route
        );

    // A real manifest and real files behind MapStaticAssets(); the endpoints are invoked in memory like any other.
    private static void MapRealAssets(ExportHost host, string[] names)
    {
        const string Package = "NetEvolve.ForgeCMS.Theme.Default";
        var web = Path.Combine(host.Work, "wwwroot", Package);
        _ = Directory.CreateDirectory(web);
        var entries = new List<object>();
        foreach (var name in names)
        {
            File.WriteAllBytes(Path.Combine(web, name), Css);
            entries.Add(
                new
                {
                    Route = $"_content/{Package}/{name}",
                    AssetFile = $"{Package}/{name}",
                    Selectors = Array.Empty<object>(),
                    ResponseHeaders = new[]
                    {
                        new
                        {
                            Name = "Content-Length",
                            Value = Css.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        },
                        new { Name = "ETag", Value = $"\"{name}\"" },
                        new { Name = "Last-Modified", Value = "Mon, 01 Jan 2024 00:00:00 GMT" },
                    },
                    EndpointProperties = Array.Empty<object>(),
                }
            );
        }

        var manifest = Path.Combine(host.Work, "default.staticwebassets.endpoints.json");
        File.WriteAllText(
            manifest,
            System.Text.Json.JsonSerializer.Serialize(
                new
                {
                    Version = 1,
                    ManifestType = "Publish",
                    Endpoints = entries,
                }
            )
        );
        _ = ((IEndpointRouteBuilder)host.App).MapStaticAssets(manifest);
    }

    private static RequestDelegate Body(byte[] bytes) => c => c.Response.Body.WriteAsync(bytes).AsTask();

    private static async Task<ExportHost> StartAsync(
        CancellationToken ct,
        Action<IServiceCollection, RoutingHostParts>? configure = null,
        params EndpointDataSource[] sources
    )
    {
        ct.ThrowIfCancellationRequested();
        var host = await ExportHost.StartStandardAsync(configureServices: configure, cancellationToken: ct);
        foreach (var source in sources)
        {
            ((IEndpointRouteBuilder)host.App).DataSources.Add(source);
        }

        return host;
    }

    private static string Out(ExportHost host, string address) =>
        Path.Combine(host.Output, address.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

    private static IEnumerable<string> Everything(ExportResult r, ExportHost host) =>
        r.Exported.Concat(r.Skipped).Concat(r.Failed).Concat(host.Warnings);

    [Test]
    public async Task Export_ThemeAsset_IsWrittenAtItsFingerprintedAndItsPlainAddressWithTheServedBytes(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var acceptEncoding = "unset";
        var plain = Asset("_content/Pkg/theme.css", c =>
        {
            acceptEncoding = c.Request.Headers.AcceptEncoding.ToString();
            return Body(Css)(c);
        });
        var fingerprinted = Asset("_content/Pkg/theme.abc123.css", Body(Css));
        await using var host = await StartAsync(ct, null, new StandIn(plain, fingerprinted));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Exported)
            .Contains("/_content/Pkg/theme.css")
            .And.Contains("/_content/Pkg/theme.abc123.css");
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Out(host, "/_content/Pkg/theme.css"), ct))
            .IsEquivalentTo(Css);
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Out(host, "/_content/Pkg/theme.abc123.css"), ct))
            .IsEquivalentTo(Css);
        _ = await Assert.That(acceptEncoding).IsEqualTo(string.Empty);
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_FingerprintedAssetWithALabel_AlsoWritesThePlainAddressAndNoAddressTwice(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var fingerprinted = Asset(
            "_content/Pkg/app.abc123.js",
            c =>
            {
                return Body(Css)(c);
            },
            properties: [new StaticAssetProperty("label", "_content/Pkg/app.js")]
        );
        var plain = Asset("_content/Pkg/app.js", Body(Css));
        await using var host = await StartAsync(ct, null, new StandIn(fingerprinted, plain));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(File.Exists(Out(host, "/_content/Pkg/app.js"))).IsTrue();
        _ = await Assert.That(result.Exported.Count(e => e == "/_content/Pkg/app.js")).IsEqualTo(1);
    }

    [Test]
    public async Task Export_RoutesOutsideContent_AreNotExported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string[] routes =
        [
            "_framework/blazor.web.js",
            "_contentX/Pkg/a.css",
            "_content",
            "other/_content/Pkg/a.css",
            "_Content/Pkg/a.css",
            "/_content/Pkg/a.css",
            "app.css",
        ];
        var plainEndpoint = new Endpoint(Body(Css), EndpointMetadataCollection.Empty, "not a static asset");
        await using var host = await StartAsync(
            ct,
            null,
            new StandIn([.. routes.Select(r => Asset(r, Body(Css))), plainEndpoint])
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(Directory.EnumerateDirectories(host.Output).Select(Path.GetFileName))
            .DoesNotContain("_framework");
        _ = await Assert.That(Directory.Exists(Out(host, "/_contentX"))).IsFalse();
        _ = await Assert.That(Directory.Exists(Out(host, "/other"))).IsFalse();
        _ = await Assert.That(Directory.Exists(Out(host, "/_content"))).IsFalse();
        _ = await Assert.That(File.Exists(Out(host, "/app.css"))).IsFalse();
        _ = await Assert
            .That(Everything(result, host).Any(e => e.Contains("a.css", StringComparison.Ordinal)))
            .IsFalse();
        _ = await Assert
            .That(host.Warnings.Any(w => w.Contains("MapStaticAssets", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task Export_VariantsAndPrecompressedCopies_AreNeverWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var gzip = Encoding.UTF8.GetBytes("GZIP");
        Endpoint[] endpoints =
        [
            Asset(
                "_content/Pkg/theme.css",
                Body(gzip),
                selectors: [new StaticAssetSelector("Content-Encoding", "gzip", "0.9")]
            ),
            Asset(
                "_content/Pkg/theme.css",
                Body(gzip),
                headers: [new StaticAssetResponseHeader("content-encoding", "br")]
            ),
            Asset("_content/Pkg/theme.css.gz", Body(gzip)),
            Asset("_content/Pkg/theme.css.br", Body(gzip)),
            Asset("_content/Pkg/theme.css", Body(Css)),
        ];
        await using var host = await StartAsync(ct, null, new StandIn(endpoints));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(await File.ReadAllBytesAsync(Out(host, "/_content/Pkg/theme.css"), ct))
            .IsEquivalentTo(Css);
        _ = await Assert.That(File.Exists(Out(host, "/_content/Pkg/theme.css.gz"))).IsFalse();
        _ = await Assert.That(File.Exists(Out(host, "/_content/Pkg/theme.css.br"))).IsFalse();
        _ = await Assert.That(Everything(result, host).Any(e => e.Contains(".gz", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Export_PackageFilesThatAreNoWebAssets_AreSkippedAndListed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string[] routes =
        [
            "_content/Pkg/LICENSE",
            "_content/Pkg/README.md",
            "_content/Pkg/notes.txt",
            "_content/Pkg/ok.woff2",
        ];
        await using var host = await StartAsync(ct, null, new StandIn([.. routes.Select(r => Asset(r, Body(Css)))]));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Skipped)
            .Contains("/_content/Pkg/LICENSE")
            .And.Contains("/_content/Pkg/README.md")
            .And.Contains("/_content/Pkg/notes.txt");
        _ = await Assert.That(result.Exported).Contains("/_content/Pkg/ok.woff2");
        _ = await Assert.That(File.Exists(Out(host, "/_content/Pkg/LICENSE"))).IsFalse();
        _ = await Assert.That(File.Exists(Out(host, "/_content/Pkg/README.md"))).IsFalse();
    }

    [Test]
    [Arguments("_content/../x.css")]
    [Arguments("_content/Pkg/../../x.css")]
    [Arguments("_content/Pkg/%2e%2e/x.css")]
    [Arguments("_content/Pkg%2Fx.css")]
    [Arguments("_content/Pkg%5Cx.css")]
    [Arguments("_content/Pkg\\x.css")]
    [Arguments("_content/C:x.css")]
    [Arguments("_content/Pkg/x\u0001.css")]
    [Arguments("_content/Pkg/x\n.css")]
    [Arguments("_content/Pkg/{name}.css")]
    [Arguments("_content/Pkg/{**rest}")]
    [Arguments("_content/Pkg/{*rest}.css")]
    [Arguments("_content/Pkg//x.css")]
    [Arguments("_content/Pkg/")]
    [Arguments("_content/Pkg/x.css#frag")]
    public async Task Export_MaliciousRoute_IsSkippedWithASanitizedWarningAndNothingIsWritten(
        string route,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, null, new StandIn(Asset(route, Body(Css))));
        var before = Directory.EnumerateFiles(host.Work, "*", SearchOption.AllDirectories).Count();

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported.Any(e => e.StartsWith("/_content", StringComparison.Ordinal))).IsFalse();
        _ = await Assert
            .That(result.Skipped.Count(s => s.StartsWith("/_content", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert.That(Everything(result, host).Any(e => e.Any(char.IsControl))).IsFalse();
        _ = await Assert.That(Directory.Exists(Out(host, "/_content"))).IsFalse();
        _ = await Assert.That(Directory.EnumerateFiles(host.Work, "x.css", SearchOption.AllDirectories)).IsEmpty();
        _ = await Assert.That(before).IsEqualTo(0);
    }

    [Test]
    public async Task Export_EndpointThatAnswersNot200OrEncodesContent_IsSkippedAndNothingIsWritten(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var missing = Asset("_content/Pkg/missing.css", c =>
        {
            c.Response.StatusCode = StatusCodes.Status404NotFound;
            return Body(Css)(c);
        });
        var encoded = Asset("_content/Pkg/encoded.css", c =>
        {
            c.Response.Headers.ContentEncoding = "gzip";
            return Body(Css)(c);
        });
        var undeliverable = Asset("_content/Pkg/none.css");
        await using var host = await StartAsync(ct, null, new StandIn(missing, encoded, undeliverable));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Skipped)
            .Contains("/_content/Pkg/missing.css")
            .And.Contains("/_content/Pkg/encoded.css")
            .And.Contains("/_content/Pkg/none.css");
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, "*.css", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_OversizedOrFailingAsset_IsFailedWithoutAFileAndTheRestContinues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var big = Asset("_content/Pkg/big.css", c =>
            c.Response.Body.WriteAsync(new byte[StaticExporter.MaxFileBytes + 1]).AsTask()
        );
        var broken = Asset("_content/Pkg/broken.css", _ => throw new InvalidOperationException("boom"));
        var good = Asset("_content/Pkg/good.css", Body(Css));
        await using var host = await StartAsync(ct, null, new StandIn(big, broken, good));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/_content/Pkg/big.css").And.Contains("/_content/Pkg/broken.css");
        _ = await Assert.That(result.Exported).Contains("/_content/Pkg/good.css");
        _ = await Assert.That(File.Exists(Out(host, "/_content/Pkg/big.css"))).IsFalse();
        _ = await Assert.That(Directory.EnumerateFiles(host.Output, ".*", SearchOption.AllDirectories)).IsEmpty();
    }

    [Test]
    public async Task Export_AssetAtTheLimit_IsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var edge = Asset("_content/Pkg/edge.css", c =>
            c.Response.Body.WriteAsync(new byte[StaticExporter.MaxFileBytes]).AsTask()
        );
        await using var host = await StartAsync(ct, null, new StandIn(edge));

        _ = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(new FileInfo(Out(host, "/_content/Pkg/edge.css")).Length)
            .IsEqualTo(StaticExporter.MaxFileBytes);
    }

    [Test]
    public async Task Export_CanceledWhileInvokingAnEndpoint_PropagatesAndLeavesNoFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var slow = Asset("_content/Pkg/slow.css", async c =>
        {
            await c.Response.Body.WriteAsync(Css, cts.Token);
            await cts.CancelAsync();
            cts.Token.ThrowIfCancellationRequested();
        });
        await using var host = await StartAsync(ct, null, new StandIn(slow));

        _ = await Assert
            .That(async () => await host.ExportAsync(cancellationToken: cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert
            .That(
                Directory
                    .EnumerateFiles(host.Output, "*", SearchOption.AllDirectories)
                    .Any(f =>
                        f.Contains("slow", StringComparison.Ordinal) || f.EndsWith(".tmp", StringComparison.Ordinal)
                    )
            )
            .IsFalse();
    }

    [Test]
    public async Task Export_AssetCollidingWithAnotherExportedFile_IsSkippedWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var file = Asset("_content/Pkg/a.css", Body(Css));
        var below = Asset("_content/Pkg/a.css/b.css", Body(Css));
        await using var host = await StartAsync(ct, null, new StandIn(file, below));

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).Contains("/_content/Pkg/a.css");
        _ = await Assert.That(result.Skipped).Contains("/_content/Pkg/a.css/b.css");
        _ = await Assert.That(host.Warnings.Any(w => w.Contains("a.css/b.css", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task Export_HostWithoutStaticAssets_GetsExactlyOneWarningAndPagesAreStillWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Skipped.Count(s => s.StartsWith("/_content", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert
            .That(host.Warnings.Count(w => w.Contains("MapStaticAssets", StringComparison.Ordinal)))
            .IsEqualTo(1);
        _ = await Assert
            .That(Everything(result, host).Any(e => e.Contains(host.Work, StringComparison.Ordinal)))
            .IsFalse();
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "index.html"))).IsTrue();
    }

    [Test]
    public async Task Export_EndpointsEnumerationFailure_IsFailedWithoutDetailsAndPagesAreStillWritten(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, null, new Throwing());

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("static assets");
        _ = await Assert.That(result.Skipped.Any(s => s.StartsWith("/_content", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "index.html"))).IsTrue();
    }

    [Test]
    public async Task Export_SymbolicLinkedDirectoryInsideTheOutput_IsNeverFollowedForThemeAssets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, null, new StandIn(Asset("_content/Pkg/a.css", Body(Css))));
        var outside = Path.Combine(host.Work, "outside");
        _ = Directory.CreateDirectory(outside);
        _ = Directory.CreateDirectory(host.Output);
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Output, "_content"), outside);

        var result = await host.ExportAsync(overwrite: true, cancellationToken: ct);

        _ = await Assert.That(result.Failed).Contains("/_content/Pkg/a.css");
        _ = await Assert
            .That(Directory.EnumerateFileSystemEntries(outside, "*", SearchOption.AllDirectories))
            .IsEmpty();
    }

    private static void SyncArray(BoundedBuffer b, byte[] x) => b.Write(x, 0, x.Length);

    private static void SyncSpan(BoundedBuffer b, byte[] x) => b.Write(x.AsSpan());

    private static void SyncByte(BoundedBuffer b, byte[] x)
    {
        b.WriteByte(x[0]);
        b.WriteByte(x[0]);
        b.WriteByte(x[0]);
    }

    private static Task Wrap(Action<BoundedBuffer, byte[]> write, BoundedBuffer b, byte[] x)
    {
        write(b, x);
        return Task.CompletedTask;
    }

    [Test]
    public async Task BoundedBuffer_RefusesEveryWriteOverloadBeyondItsLimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        byte[] bytes = [1, 2, 3];
        Func<byte[], int, int, CancellationToken, Task> viaArray;

        foreach (
            var write in new Func<BoundedBuffer, Task>[]
            {
                b => Wrap(SyncArray, b, bytes),
                b => Wrap(SyncSpan, b, bytes),
                b => Wrap(SyncByte, b, bytes),
                b => ((Func<byte[], int, int, CancellationToken, Task>)b.WriteAsync)(bytes, 0, 3, ct),
                b => b.WriteAsync(bytes.AsMemory(), ct).AsTask(),
            }
        )
        {
            using var buffer = new BoundedBuffer(2);
            _ = await Assert.That(async () => await write(buffer)).Throws<IOException>();
        }

        using var fits = new BoundedBuffer(3);
        viaArray = fits.WriteAsync;
        await viaArray(bytes, 0, 1, ct);
        await fits.WriteAsync(bytes.AsMemory(1), ct);
        _ = await Assert.That(fits.Length).IsEqualTo(3);
    }

    [Test]
    public async Task Export_SiteWithTheDefaultTheme_HasEveryReferencedThemeAssetInTheOutput(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, (s, p) =>
            _ = s.Configure<ForgeThemeOptions>(o =>
                {
                    o.Themes.Clear();
                    o.Themes.Add(new DefaultTheme());
                })
                .Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure))
        );
        MapRealAssets(
            host,
            [
                "theme.css",
                "theme.js",
                "code.js",
                "favicon.svg",
                "theme.fp1.css",
                "theme.fp2.js",
                "code.fp3.js",
                "LICENSE",
            ]
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        var html = await File.ReadAllTextAsync(Path.Combine(host.Output, "index.html"), ct);
        var references = Regex
            .Matches(html, "(?:href|src)=\"(/_content/[^\"]+)\"")
            .Select(m => m.Groups[1].Value)
            .ToList();
        _ = await Assert.That(references).IsNotEmpty();
        foreach (var reference in references)
        {
            _ = await Assert.That(File.Exists(Out(host, reference))).IsTrue();
        }

        _ = await Assert.That(result.Failed).IsEmpty();
    }

    [Test]
    public async Task Export_RealStaticAssetsManifest_ExportsPlainAndFingerprintedRoutes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);
        var web = Path.Combine(host.Work, "wwwroot", "Pkg");
        _ = Directory.CreateDirectory(web);
        await File.WriteAllBytesAsync(Path.Combine(web, "theme.css"), Css, ct);
        await File.WriteAllBytesAsync(Path.Combine(web, "theme.css.gz"), [1, 2, 3], ct);
        var manifest = Path.Combine(host.Work, "x.staticwebassets.endpoints.json");
        await File.WriteAllTextAsync(
            manifest,
            """
            {"Version":1,"ManifestType":"Publish","Endpoints":[
            {"Route":"_content/Pkg/theme.css","AssetFile":"Pkg/theme.css.gz","Selectors":[{"Name":"Content-Encoding","Value":"gzip","Quality":"0.1"}],"ResponseHeaders":[{"Name":"Content-Length","Value":"3"},{"Name":"Content-Encoding","Value":"gzip"},{"Name":"ETag","Value":"\"abc-gz\""},{"Name":"Last-Modified","Value":"Mon, 01 Jan 2024 00:00:00 GMT"},{"Name":"Content-Type","Value":"text/css"}],"EndpointProperties":[]},
            {"Route":"_content/Pkg/theme.css","AssetFile":"Pkg/theme.css","Selectors":[],"ResponseHeaders":[{"Name":"Content-Length","Value":"16"},{"Name":"ETag","Value":"\"abc\""},{"Name":"Last-Modified","Value":"Mon, 01 Jan 2024 00:00:00 GMT"},{"Name":"Content-Type","Value":"text/css"}],"EndpointProperties":[]},
            {"Route":"_content/Pkg/theme.abc.css","AssetFile":"Pkg/theme.css","Selectors":[],"ResponseHeaders":[{"Name":"Content-Length","Value":"16"},{"Name":"ETag","Value":"\"abc\""},{"Name":"Last-Modified","Value":"Mon, 01 Jan 2024 00:00:00 GMT"},{"Name":"Content-Type","Value":"text/css"}],"EndpointProperties":[{"Name":"label","Value":"_content/Pkg/theme.css"}]}]}
            """,
            ct
        );
        _ = ((IEndpointRouteBuilder)host.App).MapStaticAssets(manifest);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert
            .That(result.Exported)
            .Contains("/_content/Pkg/theme.css")
            .And.Contains("/_content/Pkg/theme.abc.css");
        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Out(host, "/_content/Pkg/theme.css"), ct))
            .IsEquivalentTo(Css);
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Out(host, "/_content/Pkg/theme.abc.css"), ct))
            .IsEquivalentTo(Css);
    }
}
