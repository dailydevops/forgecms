namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>A unique temporary directory that is removed with the instance.</summary>
internal sealed class TempDirectory : IDisposable
{
    internal string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "forgecms-auditfs-" + Guid.NewGuid().ToString("N"));

    internal TempDirectory() => _ = Directory.CreateDirectory(Path);

    public void Dispose()
    {
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                foreach (var directory in Directory.EnumerateDirectories(Path, "*", SearchOption.AllDirectories))
                {
                    File.SetUnixFileMode(
                        directory,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    );
                }

                File.SetUnixFileMode(
                    Path,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
            }

            Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }
}

/// <summary>Records what a reporter replaced.</summary>
internal sealed class RecordingSink : IContentDiagnosticsSink
{
    private readonly Lock _gate = new();
    private readonly List<(string Owner, IReadOnlyCollection<ContentDiagnosticEntry> Entries)> _calls = [];

    internal IReadOnlyList<(string Owner, IReadOnlyCollection<ContentDiagnosticEntry> Entries)> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    public void ReplaceForSource(string owner, string sourcePath, IReadOnlyCollection<ContentDiagnosticEntry> entries) =>
        throw new NotSupportedException();

    public void ReplaceAll(string owner, IReadOnlyCollection<ContentDiagnosticEntry> entries, int droppedByReporter = 0)
    {
        lock (_gate)
        {
            _calls.Add((owner, entries));
        }
    }

    public void NotifyIndexRebuilt() { }
}

internal static class AuditSamples
{
    internal static AuditEntry Entry(
        string id,
        DateTimeOffset? at = null,
        string? subject = "user-1",
        string target = "docs/a.md"
    ) =>
        new(
            id,
            at ?? new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero),
            subject,
            subject is null ? AuditSource.FileSystem : AuditSource.Admin,
            AuditAction.Updated,
            AuditTargetType.Content,
            target,
            "target-id",
            "v1"
        );
}
