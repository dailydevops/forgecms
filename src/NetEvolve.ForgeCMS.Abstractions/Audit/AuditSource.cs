namespace NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>Where a recorded change came from.</summary>
public enum AuditSource
{
    /// <summary>A command of a signed-in actor, for example from the admin.</summary>
    Admin,

    /// <summary>A change found in the file system, for example by the file watcher; no actor is known.</summary>
    FileSystem,
}
