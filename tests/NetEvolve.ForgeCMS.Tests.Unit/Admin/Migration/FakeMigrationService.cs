namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;

using NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>A migration service double: records every call and answers with a configurable report.</summary>
internal sealed class FakeMigrationService : IMigrationService
{
    public IReadOnlyList<MigrationStoreDescriptor> Stores { get; set; } =
    [
        new("flatfile", MigrationStoreKind.Content),
        new("postgres", MigrationStoreKind.Content, "Synthetic database"),
        new("flatfile", MigrationStoreKind.Assets),
        new("blob", MigrationStoreKind.Assets),
        new("archive", MigrationStoreKind.Assets),
    ];

    public List<(
        MigrationStoreKind Kind,
        string Source,
        string Target,
        IReadOnlyCollection<string>? Collections,
        MigrationOptions? Options
    )> Calls { get; } = [];

    public Func<MigrationOptions?, Task>? Before { get; set; }

    public Exception? Failure { get; set; }

    /// <summary>The cancellation token of the last run.</summary>
    public CancellationToken Token { get; private set; }

    public MigrationReport Report { get; set; } = new(true, 10, 8, 2, 10, []);

    public IReadOnlyList<MigrationStoreDescriptor> GetStores() => Stores;

    public ValueTask<MigrationReport> MigrateContentAsync(
        string source,
        string target,
        IReadOnlyCollection<string>? collections = null,
        MigrationOptions? options = null,
        CancellationToken ct = default
    ) => RunAsync(MigrationStoreKind.Content, source, target, collections, options, ct);

    public ValueTask<MigrationReport> MigrateAssetsAsync(
        string source,
        string target,
        MigrationOptions? options = null,
        CancellationToken ct = default
    ) => RunAsync(MigrationStoreKind.Assets, source, target, null, options, ct);

    private async ValueTask<MigrationReport> RunAsync(
        MigrationStoreKind kind,
        string source,
        string target,
        IReadOnlyCollection<string>? collections,
        MigrationOptions? options,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Token = ct;
        Calls.Add((kind, source, target, collections, options));
        if (Before is { } before)
        {
            await before(options);
        }

        return Failure is { } failure ? throw failure : Report with { DryRun = options?.DryRun ?? true };
    }
}
