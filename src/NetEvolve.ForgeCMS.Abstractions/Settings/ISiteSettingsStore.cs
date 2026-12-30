namespace NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>
/// Reads and writes the values of one settings section. Other sections, and keys of the section that no settings type knows, are
/// never touched by a store (FR-45).
/// </summary>
public interface ISiteSettingsStore
{
    /// <summary>Reads the stored values of a section.</summary>
    /// <param name="section">The section key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The values, or <see langword="null"/> when nothing was stored for the section.</returns>
    ValueTask<IReadOnlyDictionary<string, object?>?> ReadAsync(
        string section,
        CancellationToken cancellationToken = default
    );

    /// <summary>Replaces the stored values of a section.</summary>
    /// <param name="section">The section key.</param>
    /// <param name="values">The complete values of the section.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the values are stored.</returns>
    ValueTask WriteAsync(
        string section,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default
    );
}
