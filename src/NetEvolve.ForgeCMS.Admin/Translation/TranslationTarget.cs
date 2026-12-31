namespace NetEvolve.ForgeCMS.Admin.Translation;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>One language the item could be translated into; <see cref="Path"/> is null when no variant path can be derived.</summary>
internal sealed record TranslationTarget(SiteLanguage Language, ContentPath? Path, bool Exists)
{
    internal bool Available => Path is not null && !Exists;
}
