namespace NetEvolve.ForgeCMS.ReadingAids;

/// <summary>The fixed values of the reading aids; they are constants, not options.</summary>
internal static class ReadingAidLimits
{
    /// <summary>The most posts of one collection and language for series and previous/next.</summary>
    internal const int MaxPostsPerCollection = 5_000;

    /// <summary>The number of related posts shown.</summary>
    internal const int RelatedCount = 3;

    /// <summary>The first tags of a post that are used to find related posts.</summary>
    internal const int RelatedTags = 10;

    /// <summary>The newest items of one tag that are looked at.</summary>
    internal const int RelatedItemsPerTag = 100;

    /// <summary>The page size of the index listing (its maximum).</summary>
    internal const int ListingPageSize = 100;

    /// <summary>The page size of the store query.</summary>
    internal const int QueryPageSize = 500;
}
