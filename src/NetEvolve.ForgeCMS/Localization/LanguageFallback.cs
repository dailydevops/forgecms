namespace NetEvolve.ForgeCMS.Localization;

using Microsoft.AspNetCore.Http;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Decides what a visitor gets at an address of a language that has nothing to serve there (nothing, or only a draft,
/// which counts as nothing for visitors). In fallback mode the published page of the default language, or a
/// page-local file of such a page, is served at the prefixed address; overviews, term pages, aliases and everything
/// else are not. The index stays exact per language; this is the only place that crosses languages.
/// </summary>
internal sealed class LanguageFallback(IContentRouteIndex index, ISiteConfigurationProvider configuration)
{
    /// <summary>
    /// Gets the decision for a visitor. The default-language address is looked up exactly like the index would for the
    /// request path itself, so the form with or without a trailing slash follows the same rule as everywhere else.
    /// </summary>
    /// <param name="language">The language of the prefix of <paramref name="path"/>.</param>
    /// <param name="path">The request path, already validated.</param>
    /// <param name="query">The request query, kept on a redirect.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A page, a file or a redirect to serve, or <see cref="Missing"/>.</returns>
    internal async ValueTask<RouteDecision> ResolveAsync(
        SiteLanguage language,
        string path,
        IQueryCollection query,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (configuration.Current.MissingTranslation != MissingTranslationMode.Fallback)
        {
            return Missing.Instance;
        }

        var address = LanguageAddresses.Unprefixed(language, path);
        // "/de" is the root of the language without its slash: the index moves it to "/de/" when something is served there.
        var bare = path.Length == language.Prefix.Length + 1;
        var resolution = await index.ResolveAsync(address, ct).ConfigureAwait(false);
        string? moved = null;
        if (resolution is RouteRedirect { IsDraft: false } form && SameAddress(form.Target, address))
        {
            // The other form of the address of a page: the redirect of the default language, moved under the prefix.
            moved = LanguageAddresses.Prefixed(language.Tag, form.Target);
            address = form.Target;
            resolution = await index.ResolveAsync(address, ct).ConfigureAwait(false);
        }
        else if (bare)
        {
            moved = LanguageAddresses.Prefixed(language.Tag, address);
        }

        RouteDecision served;
        switch (resolution)
        {
            case PageRoute { IsDraft: false } page
                when !await HasTranslationAsync(language, address, ct).ConfigureAwait(false):
                served = new Serve(
                    new ContentTarget(page, false)
                    {
                        Language = language.Tag,
                        IsFallback = true,
                        ViewAddress = address,
                    }
                );
                break;
            case PageAssetRoute { IsDraft: false } file when moved is null:
                return new ServeAsset(file.Path);
            default:
                return Missing.Instance;
        }

        return moved is null ? served : new Moved(AddressEncoder.Path(moved) + AddressEncoder.Query(query));
    }

    // A published translation under another address (its own permalink) keeps the default page away from this address.
    // A draft translation counts as missing: the visitor must not be able to tell it from none.
    private async ValueTask<bool> HasTranslationAsync(SiteLanguage language, string address, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var versions = await index.GetLanguageVersionsAsync(address, ct).ConfigureAwait(false);
        return versions.Any(v =>
            !v.IsDraft && string.Equals(v.Language, language.Tag, StringComparison.OrdinalIgnoreCase)
        );
    }

    private static bool SameAddress(string left, string right) =>
        string.Equals(left.TrimEnd('/'), right.TrimEnd('/'), StringComparison.Ordinal);
}
