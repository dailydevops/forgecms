namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Routing;

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>Runs the language rules of <see cref="IContentRouteIndex"/> against the flat-file route index on a temporary directory.</summary>
[InheritsTests]
public sealed class FlatFileLanguageRouteIndexContractTests : LanguageRouteIndexContractTests, IDisposable
{
    private readonly List<FlatFileFixture> _fixtures = [];
    private readonly Dictionary<IContentRouteIndex, FlatFileFixture> _byIndex = [];

    /// <inheritdoc/>
    protected override ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        IReadOnlyList<SiteLanguage> languages,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(languages);

        var fixture = new FlatFileFixture(
            $"site:\n  title: Contract\n  baseUrl: https://example.org\n  language: {languages[0].Tag}\n  languages:\n"
                + string.Concat(languages.Select(l => $"    - {{ code: {l.Tag}, name: \"{l.Name}\" }}\n"))
                + "collections:\n"
                + string.Concat(
                    collections.Select(c =>
                        $"  - name: {c.Name}\n    folder: {c.Folder}\n    urlPattern: \"{c.Pattern}\"\n    defaultSlot: PageLayout\n"
                    )
                )
        );
        _fixtures.Add(fixture);
        foreach (var file in files)
        {
            // JSON is a valid YAML flow mapping, so it serializes the nested front matter exactly.
            fixture.Write(
                file.Path,
                file.Path.EndsWith(".md", StringComparison.Ordinal)
                    ? $"---\n{JsonSerializer.Serialize(file.FrontMatter)}\n---\n{file.Body}"
                    : "binary"
            );
        }

        // The stores scan when they are resolved: the diagnostics are complete afterwards.
        _ = fixture.Store;
        var index = fixture.Services.GetRequiredService<IContentRouteIndex>();
        _byIndex[index] = fixture;
        return ValueTask.FromResult(index);
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<(string Code, string File)>? WarningsOf(IContentRouteIndex index) =>
        [
            .. _byIndex[index]
                .Services.GetRequiredService<IContentDiagnostics>()
                .GetEntries()
                .Select(e => (e.Code, e.SourcePath)),
        ];

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var fixture in _fixtures)
        {
            fixture.Dispose();
        }
    }
}
