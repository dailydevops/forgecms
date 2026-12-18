namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Model of <see cref="SiteLayout"/>.</summary>
/// <param name="PageTitle">The title of the current page.</param>
/// <param name="SiteTitle">The site title.</param>
/// <param name="Language">The language as a validated BCP 47 tag, for example <c>en-US</c>; safe for <c>&lt;html lang&gt;</c>.</param>
/// <param name="Content">The rendered body content.</param>
/// <param name="Header">The model of the <see cref="Abstractions.Templates.Header"/> slot, to be rendered where the theme wants it.</param>
/// <param name="Sidebar">The model of the <see cref="Abstractions.Templates.Sidebar"/> slot.</param>
/// <param name="Footer">The model of the <see cref="Abstractions.Templates.Footer"/> slot.</param>
public sealed record SiteLayoutModel(
    string PageTitle,
    string SiteTitle,
    string Language,
    RenderFragment Content,
    HeaderModel Header,
    SidebarModel Sidebar,
    FooterModel Footer
) : ForgeModel
{
    /// <summary>
    /// Gets a value indicating whether the page is a preview of unpublished content. The core sets it; the theme renders the preview notice.
    /// The default is <see langword="false"/>.
    /// </summary>
    public bool IsPreview { get; init; }

    /// <summary>Gets the additions to the document head, including <c>hreflang</c> alternates. The default is empty.</summary>
    public HeadModel Head { get; init; } = new();

    /// <summary>Gets the language switcher, or <see langword="null"/> when the site has one language. The default is <see langword="null"/>.</summary>
    public LanguageSwitcherModel? LanguageSwitcher { get; init; }

    /// <summary>
    /// Gets the model of the <see cref="SearchForm"/> slot, or <see langword="null"/> when the site has no search page
    /// (the search is switched off, shadowed by content, or the page belongs to a static export). The default is <see langword="null"/>.
    /// </summary>
    public SearchFormModel? Search { get; init; }
}
