namespace NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>One page of audit entries, newest first.</summary>
/// <param name="Entries">The entries of the page.</param>
/// <param name="HasMore">Whether older entries that match the query follow this page.</param>
public sealed record AuditPage(IReadOnlyList<AuditEntry> Entries, bool HasMore);
