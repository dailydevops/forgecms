namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The export of a site with several languages (WP-211d).</summary>
public class LanguageExportTests
{
    internal static Task<ExportHost> StartAsync(
        CancellationToken ct,
        MissingTranslationMode missing = MissingTranslationMode.Fallback,
        IReadOnlyList<SeedPage>? pages = null
    ) =>
        ExportHost.StartAsync(
            StandardSite.Collections(),
            pages ?? LocalizedSite.Pages(),
            languages: LocalizedSite.Languages,
            missing: missing,
            cancellationToken: ct
        );

    internal static List<string> Files(string root) =>
        [
            .. Directory
                .EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];

    [Test]
    public async Task Scratch(CancellationToken ct)
    {
        await using var host = await StartAsync(ct);
        var result = await host.ExportAsync(cancellationToken: ct);
        await File.WriteAllLinesAsync(
            "/tmp/claude-1000/s/545087671078/scratchpad/issue312impl2/files.txt",
            Files(host.Output).Concat(["--"]).Concat(result.Failed).Concat(["--"]).Concat(host.Warnings),
            ct
        );
    }
}
