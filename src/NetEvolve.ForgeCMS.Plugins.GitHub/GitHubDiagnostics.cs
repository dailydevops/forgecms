namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>Reports the problems of the plugin through the diagnostics sink: no file, no line, only the name.</summary>
internal sealed class GitHubDiagnostics(IContentDiagnosticsSink? sink = null)
{
    internal const string Owner = "plugin.github";

    /// <summary>A directive names a repository that is not on the allow-list of the host.</summary>
    internal const string NotAllowed = "GitHubRepositoryNotAllowed";

    /// <summary>A fetch kept failing after all retries.</summary>
    internal const string FetchFailed = "GitHubFetchFailed";

    internal const int MaxEntries = 100;

    private readonly Lock _gate = new();
    private readonly HashSet<string> _notAllowed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failing = new(StringComparer.OrdinalIgnoreCase);

    internal void NotAllowedName(string name) => Change(_notAllowed, name, add: true);

    internal void FetchFailedFor(string name, bool failing) => Change(_failing, name, failing);

    private void Change(HashSet<string> set, string name, bool add)
    {
        if (sink is null)
        {
            return;
        }

        lock (_gate)
        {
            if (add ? set.Count >= MaxEntries || !set.Add(name) : !set.Remove(name))
            {
                return;
            }

            sink.ReplaceAll(Owner, [.. Entries(_notAllowed, NotAllowed), .. Entries(_failing, FetchFailed)]);
        }
    }

    private static IEnumerable<ContentDiagnosticEntry> Entries(HashSet<string> names, string code) =>
        names
            .Order(StringComparer.Ordinal)
            .Select(n => new ContentDiagnosticEntry(
                ContentDiagnosticSeverity.Warning,
                code,
                string.Empty,
                null,
                null,
                code == NotAllowed
                    ? $"The repository '{n}' is not on the allow-list of the host; only its name is shown."
                    : $"The figures of the repository '{n}' could not be fetched; the last known figures stay."
            )
            {
                Arguments = ContentDiagnosticArguments.Of(("name", n)),
            });
}
