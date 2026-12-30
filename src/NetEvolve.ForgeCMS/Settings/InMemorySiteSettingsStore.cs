namespace NetEvolve.ForgeCMS.Settings;

using System.Collections.Concurrent;
using NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>Keeps the settings in memory; they are lost on restart. Durable stores are separate packages.</summary>
internal sealed class InMemorySiteSettingsStore : ISiteSettingsStore
{
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, object?>> _sections = new(
        StringComparer.Ordinal
    );

    public ValueTask<IReadOnlyDictionary<string, object?>?> ReadAsync(
        string section,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(section);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_sections.TryGetValue(section, out var values) ? values : null);
    }

    public ValueTask WriteAsync(
        string section,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(values);
        cancellationToken.ThrowIfCancellationRequested();
        // A copy, so a later change of the caller's dictionary cannot alter what is stored.
        _sections[section] = new Dictionary<string, object?>(values, StringComparer.Ordinal);
        return ValueTask.CompletedTask;
    }
}
