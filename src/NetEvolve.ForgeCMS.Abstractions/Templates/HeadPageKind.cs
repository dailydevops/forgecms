namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>The kind of page a <see cref="HeadModel"/> describes. A head contribution decides from it, for example, which structured data fits.</summary>
public enum HeadPageKind
{
    /// <summary>A content page that is not an article: any layout other than <see cref="PostLayout"/>.</summary>
    Page = 0,

    /// <summary>A content page rendered with <see cref="PostLayout"/>.</summary>
    Article,

    /// <summary>The start page of the site (or of a language), a content page or an overview served at its root.</summary>
    Home,

    /// <summary>The overview of a collection or folder.</summary>
    Overview,

    /// <summary>The page of one tag or category.</summary>
    TermPage,

    /// <summary>The overview of all tags or all categories.</summary>
    TermOverview,

    /// <summary>The page of one author.</summary>
    Author,

    /// <summary>The overview of all authors.</summary>
    AuthorOverview,

    /// <summary>The search page.</summary>
    Search,

    /// <summary>The not-found page.</summary>
    NotFound,
}
