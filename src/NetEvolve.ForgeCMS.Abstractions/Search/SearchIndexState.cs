namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>How far the answer of an index can be trusted.</summary>
public enum SearchIndexState
{
    /// <summary>The first <see cref="ISearchIndex.ReplaceAllAsync"/> has completed.</summary>
    Ready,

    /// <summary>No <see cref="ISearchIndex.ReplaceAllAsync"/> has completed yet; the answer may miss documents.</summary>
    Building,
}
