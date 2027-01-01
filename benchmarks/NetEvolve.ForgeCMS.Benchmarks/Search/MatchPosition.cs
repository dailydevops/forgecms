namespace NetEvolve.ForgeCMS.Benchmarks.Search;

/// <summary>Where the searched word is.</summary>
public enum MatchPosition
{
    /// <summary>The first word of the body.</summary>
    Early,

    /// <summary>The last word of the body.</summary>
    Late,

    /// <summary>In the title only.</summary>
    TitleOnly,
}
