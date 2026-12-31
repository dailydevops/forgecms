namespace NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>
/// Translates text segments with a machine translation service. A provider is registered with
/// <see cref="TranslationBuilderExtensions.AddTranslationProvider{TProvider}"/>; the admin names it to the user and sends nothing
/// before the user has confirmed.
/// </summary>
/// <remarks>
/// A provider never sees structure: it receives plain text segments made by <see cref="TranslationDocument"/>, from which code blocks,
/// directives (<c>:::name</c>), URLs, front matter keys and template or placeholder syntax are already removed. It must return exactly one
/// translated segment per input segment, in the same order, and must not merge, split, add or drop segments. API keys come from the host
/// configuration and never from the content.
/// </remarks>
public interface ITranslationProvider
{
    /// <summary>Gets the stable name of the provider, for example <c>DeepL</c>. The admin shows it to the user before content is sent.</summary>
    string Name { get; }

    /// <summary>Translates the segments.</summary>
    /// <param name="segments">The text segments in document order; never empty strings.</param>
    /// <param name="sourceLanguage">The language tag of the text (<see cref="Configuration.SiteLanguage.Tag"/>).</param>
    /// <param name="targetLanguage">The language tag to translate into.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The translated segments, or a failure with a reason. A provider reports expected failures (quota, unsupported language, service error) as a failure result instead of throwing.</returns>
    ValueTask<TranslationResult> TranslateAsync(
        IReadOnlyList<string> segments,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken ct
    );
}
