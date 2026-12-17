namespace NetEvolve.ForgeCMS.Rendering;

/// <summary>Composes the document title.</summary>
internal static class PageTitles
{
    /// <summary>
    /// Returns <c>page title – site title</c>, or the site title alone on the start page and for a page without a title.
    /// </summary>
    internal static string Compose(string? pageTitle, string siteTitle, bool isStart) =>
        isStart || string.IsNullOrWhiteSpace(pageTitle) ? siteTitle : $"{pageTitle.Trim()} \u2013 {siteTitle}";
}
