namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;

/// <summary>Runs the <see cref="IContentStore"/> contract against the flat-file store on a temporary directory.</summary>
[InheritsTests]
public sealed class FlatFileContentStoreContractTests : ContentStoreContractTests, IDisposable
{
    private FlatFileFixture? _fixture;

    /// <inheritdoc/>
    protected override bool EnforcesCollectionOfPath => true;

    /// <inheritdoc/>
    protected override ValueTask PrepareCollectionsAsync(IReadOnlyList<string> collections)
    {
        _fixture = new FlatFileFixture(
            "site:\n  title: Contract\n  baseUrl: https://example.org\n"
                + "  language: en\n  languages: [en, de]\ncollections:\n"
                + string.Concat(
                    collections.Select(c =>
                        $"  - name: {c}\n    folder: {(c == "manual" ? ManualFolder : c)}\n    urlPattern: /{c}/{{{(c == "blog" ? "slug" : "path")}}}\n    defaultSlot: PageLayout\n"
                    )
                )
        );
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    protected override IContentStore CreateStore() => _fixture!.Store;

    /// <inheritdoc/>
    public void Dispose() => _fixture?.Dispose();
}
