namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

/// <summary>URL form of the follow-up pages of a collection overview.</summary>
public enum PagingStyle
{
    /// <summary>The page is a path suffix: page 2 of <c>/posts</c> is <c>/posts/page/2</c>.</summary>
    Path,

    /// <summary>The page is a query parameter: page 2 of <c>/posts</c> is <c>/posts?page=2</c>.</summary>
    Query,
}
