namespace NetEvolve.ForgeCMS.Admin.Translation;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>
/// What the user confirms before anything is sent: the provider, the language pair and the amount of text. Making a preview sends nothing;
/// only <see cref="TranslationWorkflow.ConfirmAsync"/> does.
/// </summary>
internal sealed record TranslationPreview(
    ContentItem Source,
    string SourceLanguage,
    SiteLanguage Target,
    ContentPath TargetPath,
    ITranslationProvider Provider,
    TranslationDocument Document,
    IReadOnlyList<string> FrontMatterKeys,
    int SegmentCount,
    int CharacterCount,
    int WordCount
);
