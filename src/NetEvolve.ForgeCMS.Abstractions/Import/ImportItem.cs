namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>One item of an import and its outcome.</summary>
/// <param name="Path">The content path of the item.</param>
/// <param name="Status">What happened, or in a dry run would happen, to the item.</param>
public sealed record ImportItem(string Path, ImportItemStatus Status);
