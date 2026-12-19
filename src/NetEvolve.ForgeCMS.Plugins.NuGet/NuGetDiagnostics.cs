namespace NetEvolve.ForgeCMS.Plugins.NuGet;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>Reports the problems of the plugin through the diagnostics sink: own codes, the package id, no file and no line.</summary>
internal sealed class NuGetDiagnostics(IServiceProvider services)
{
    /// <summary>The owner of the entries about directives.</summary>
    internal const string DirectiveOwner = "nuget.directive";

    /// <summary>The owner of the entries about the fetch.</summary>
    internal const string FetchOwner = "nuget.fetch";

    /// <summary>A directive names a package that is not on the host's list, or an invalid id.</summary>
    internal const string NotListedCode = "NuGetPackageNotListed";

    /// <summary>The figures of a listed package could not be fetched repeatedly.</summary>
    internal const string FetchFailedCode = "NuGetFetchFailed";

    private const int MaxNotListed = 100;

    private readonly Lock _gate = new();
    private readonly SortedDictionary<string, ContentDiagnosticEntry> _notListed = new(StringComparer.Ordinal);

    /// <summary>Reports that a directive names <paramref name="id"/> although the host did not list it (once per id).</summary>
    internal void NotListed(string id)
    {
        var shown = ContentDiagnosticText.Clean(id);
        lock (_gate)
        {
            if (_notListed.Count >= MaxNotListed || _notListed.ContainsKey(shown))
            {
                return;
            }

            _notListed[shown] = Entry(
                NotListedCode,
                $"The NuGet package '{shown}' is not on the list of packages of the host (or is not a valid package id); only its name is shown.",
                shown
            );
            Replace(DirectiveOwner, [.. _notListed.Values]);
        }
    }

    /// <summary>Replaces the entries about packages whose fetch keeps failing.</summary>
    internal void FetchFailed(IReadOnlyCollection<string> ids) =>
        Replace(
            FetchOwner,
            [
                .. ids.Select(id =>
                    Entry(
                        FetchFailedCode,
                        $"The figures of the NuGet package '{ContentDiagnosticText.Clean(id)}' could not be fetched.",
                        id
                    )
                ),
            ]
        );

    private static ContentDiagnosticEntry Entry(string code, string message, string id) =>
        new(ContentDiagnosticSeverity.Warning, code, string.Empty, null, null, message)
        {
            Arguments = ContentDiagnosticArguments.Of(("package", id)),
        };

    private void Replace(string owner, ContentDiagnosticEntry[] entries) =>
        services.GetService<IContentDiagnosticsSink>()?.ReplaceAll(owner, entries);
}
