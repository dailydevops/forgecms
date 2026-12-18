namespace NetEvolve.ForgeCMS.Audit;

/// <summary>Options of the audit log (<c>ForgeCmsOptions.Audit</c>).</summary>
public sealed class AuditOptions
{
    /// <summary>
    /// Gets or sets the directory the audit file store (see the audit file store work package) writes to. The default is
    /// <see langword="null"/>. This value is not validated and has no effect yet.
    /// </summary>
    public string? DataDirectory { get; set; }
}
