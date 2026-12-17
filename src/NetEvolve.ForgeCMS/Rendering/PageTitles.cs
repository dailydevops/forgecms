namespace NetEvolve.ForgeCMS.Rendering;

/// <summary>Chooses the page title handed to the theme; the theme composes the document title.</summary>
internal static class PageTitles
{
    /// <summary>Returns the trimmed page title, or an empty string on the start page and for a page without a title.</summary>
    internal static string Plain(string? pageTitle, bool isStart) =>
        isStart || string.IsNullOrWhiteSpace(pageTitle) ? string.Empty : pageTitle.Trim();
}
