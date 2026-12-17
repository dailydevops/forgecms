namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Routing;

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

/// <summary>Runs the <see cref="IContentRouteIndex"/> contract against the flat-file route index on a temporary directory.</summary>
[InheritsTests]
public sealed class FlatFileRouteIndexContractTests : RouteIndexContractTests, IDisposable
{
    private readonly List<FlatFileFixture> _fixtures = [];

    /// <inheritdoc/>
    protected override ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        ReservedPrefixSet reserved,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        ArgumentNullException.ThrowIfNull(collections);
        ArgumentNullException.ThrowIfNull(files);

        var fixture = new FlatFileFixture(
            "site:\n  title: Contract\n  baseUrl: https://example.org\ncollections:\n"
                + string.Concat(
                    collections.Select(c =>
                        $"  - name: {c.Name}\n    folder: {c.Folder}\n    urlPattern: \"{c.Pattern}\"\n    defaultSlot: PageLayout\n"
                    )
                )
        );
        _fixtures.Add(fixture);
        fixture.Reserved = reserved;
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

        return ValueTask.FromResult(fixture.Services.GetRequiredService<IContentRouteIndex>());
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var fixture in _fixtures)
        {
            fixture.Dispose();
        }
    }
}
