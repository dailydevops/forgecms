namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>How far the answer of an index can be trusted.</summary>
public enum SearchIndexState
{
    /// <summary>The index holds every published item.</summary>
    Ready,

    /// <summary>The first build has not finished; the answer may miss documents.</summary>
    Building,
}
