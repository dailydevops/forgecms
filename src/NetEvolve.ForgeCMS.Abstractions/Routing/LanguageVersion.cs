namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>One language version of a page: the same content in one language, see <see cref="IContentRouteIndex.GetLanguageVersionsAsync"/>.</summary>
/// <param name="Language">The tag of the language, as <see cref="Configuration.SiteLanguage.Tag"/>.</param>
/// <param name="Address">The public address of this version in its canonical form, including the language prefix of a non-default language.</param>
/// <param name="IsDraft">Whether the version is a draft (own flag or cascade, as <see cref="ContentAddress.IsDraft"/>). Drafts are listed so that a caller can tell "missing" from "not public"; a caller never shows them to visitors.</param>
public sealed record LanguageVersion(string Language, string Address, bool IsDraft);
