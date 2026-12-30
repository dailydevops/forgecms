namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>Options of one migration run.</summary>
public sealed record MigrationOptions
{
    /// <summary>Gets a value indicating whether the run only plans the work and writes nothing; the default is <see langword="true"/>.</summary>
    public bool DryRun { get; init; } = true;

    /// <summary>Gets the receiver of progress reports, or <see langword="null"/> for none.</summary>
    public IProgress<MigrationProgress>? Progress { get; init; }
}
