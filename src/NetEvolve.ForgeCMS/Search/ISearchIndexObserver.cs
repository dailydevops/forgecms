namespace NetEvolve.ForgeCMS.Search;

/// <summary>
/// Internal seam for the metrics of the search index (#59). The core registers no implementation and the seam is no
/// public contract; a registered observer is told about every finished build and every batch of per-item updates.
/// It never receives search text.
/// </summary>
internal interface ISearchIndexObserver
{
    /// <summary>A build finished (or failed); <paramref name="documents"/> is the number handed to the index.</summary>
    void BuildFinished(int documents, TimeSpan duration, bool succeeded);

    /// <summary>A batch of per-item updates was applied.</summary>
    void ItemsApplied(int count);
}
