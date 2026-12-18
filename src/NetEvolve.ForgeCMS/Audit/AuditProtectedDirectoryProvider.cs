namespace NetEvolve.ForgeCMS.Audit;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Storage;

/// <summary>
/// Announces the audit directory, so that the export and the static on demand store refuse to write into it.
/// </summary>
internal sealed class AuditProtectedDirectoryProvider(IOptions<ForgeCmsOptions> options) : IProtectedDirectoryProvider
{
    public IReadOnlyCollection<string> GetProtectedDirectories() =>
        options.Value.Audit.DataDirectory is { } directory && !string.IsNullOrWhiteSpace(directory)
            ? [Path.GetFullPath(directory)]
            : [];
}
