namespace NetEvolve.ForgeCMS.Tests.Integration.Robots;

using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class RobotsExportTests
{
    private static Task<ExportHost> StartAsync(
        bool serve = false,
        Action<ForgeCmsOptions>? options = null,
        Action<string>? prepareWebRoot = null,
        CancellationToken ct = default
    ) =>
        ExportHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            configureServices: (s, parts) =>
            {
                ArgumentNullException.ThrowIfNull(parts);
                _ = s.PostConfigure<ForgeCmsOptions>(o => options?.Invoke(o));
                var builder = new ForgeCmsBuilder(s).AddForgeCmsPlugin<ZetaRobotsPlugin>();
                _ = builder.AddForgeCmsPlugin<AlphaRobotsPlugin>();
            },
            serve: serve,
            prepareWebRoot: prepareWebRoot,
            cancellationToken: ct
        );

    [Test]
    public async Task Export_WritesTheFile_WithExactlyTheBytesTheServerAnswers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(serve: true, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);
        var served = await host.App.GetTestClient().GetByteArrayAsync(new Uri("/robots.txt", UriKind.Relative), ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(result.Exported).Contains("/robots.txt");
        var exported = await File.ReadAllBytesAsync(Path.Combine(host.Output, "robots.txt"), ct);
        _ = await Assert.That(exported.Length).IsGreaterThan(0);
        _ = await Assert.That(exported.SequenceEqual(served)).IsTrue();
    }

    [Test]
    public async Task Export_WritesNoFile_WhenRobotsIsOff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(options: o => o.Robots.Enabled = false, ct: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Exported).DoesNotContain("/robots.txt");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "robots.txt"))).IsFalse();
    }

    [Test]
    public async Task StaticFileInTheWebRoot_HidesTheDocument_IsReportedAtStart_AndTheExportSkipsIt(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            serve: true,
            prepareWebRoot: web => File.WriteAllText(Path.Combine(web, "robots.txt"), "User-agent: *\nDisallow: /\n"),
            ct: ct
        );

        var entries = host
            .App.Services.GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.RobotsFileHidden)
            .ToList();
        var result = await host.ExportAsync(cancellationToken: ct);

        var entry = entries.Single();
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.Arguments.Values["address"]).IsEqualTo("/robots.txt");
        _ = await Assert.That(entry.Arguments.Values["file"]).EndsWith("robots.txt");
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("robots.txt", StringComparison.Ordinal)
                )
            )
            .IsTrue();
        _ = await Assert.That(result.Skipped).Contains("/robots.txt");
        _ = await Assert.That(File.Exists(Path.Combine(host.Output, "robots.txt"))).IsFalse();
    }

    [Test]
    public async Task WithoutAStaticFile_NothingIsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(serve: true, ct: ct);

        _ = await Assert
            .That(
                host.App.Services.GetRequiredService<IContentDiagnostics>()
                    .GetEntries()
                    .Any(e => e.Code == ContentDiagnosticCodes.RobotsFileHidden)
            )
            .IsFalse();
    }
}
