namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Model of <see cref="SiteLayout"/>.</summary>
/// <param name="PageTitle">The title of the current page.</param>
/// <param name="SiteTitle">The site title.</param>
/// <param name="Language">The language as a validated BCP 47 tag, for example <c>en-US</c>; safe for <c>&lt;html lang&gt;</c>.</param>
/// <param name="Content">The rendered body content.</param>
public sealed record SiteLayoutModel(string PageTitle, string SiteTitle, string Language, RenderFragment Content)
    : ForgeModel;
