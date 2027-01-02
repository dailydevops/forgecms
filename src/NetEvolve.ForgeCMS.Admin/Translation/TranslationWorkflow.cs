namespace NetEvolve.ForgeCMS.Admin.Translation;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Translation;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Creates a draft translation of a content variant. It never overwrites: the target variant must not exist. Nothing is sent to a provider
/// before <see cref="ConfirmAsync"/>; the draft is saved with <see cref="SaveContent"/>, so authorization, audit, events and revisions apply.
/// </summary>
internal sealed class TranslationWorkflow(
    IContentStore store,
    IMediator mediator,
    ISiteConfigurationProvider site,
    IEnumerable<ITranslationProvider> providers,
    ICurrentActorService actors,
    ICmsAuthorizer authorizer
)
{
    // Front matter values worth translating; every other key is copied as it is (keys are never sent).
    private static readonly string[] TranslatableKeys = ["description", "summary", "excerpt", "subtitle"];

    // Keys only an actor who may edit all content can set (see SaveContentHandler), plus the workflow status; a translation starts without them.
    private static readonly string[] DroppedKeys =
    [
        "cascade",
        "slot",
        "permalink",
        "owner",
        "author",
        "authors",
        "publishAt",
        "status",
        "review",
    ];

    /// <summary>The registered providers by name, in registration order.</summary>
    internal IReadOnlyList<ITranslationProvider> Providers { get; } = [.. providers];

    /// <summary>May the current actor create content? Asked again before every send.</summary>
    internal ValueTask<bool> AllowedAsync(CancellationToken ct) =>
        AdminAccess.AllowedAsync(actors, authorizer, CmsRight.CreateDraft, ct);

    /// <summary>Reads the source variant; null for an invalid path or a missing item.</summary>
    internal async ValueTask<ContentItem?> FindAsync(string path, CancellationToken ct) =>
        ContentPath.TryCreate(path, out var value) ? await store.GetAsync(value, ct).ConfigureAwait(false) : null;

    /// <summary>The language of a variant: its own, or the default language of the site.</summary>
    internal string LanguageOf(ContentItem item) => item.Language ?? site.Current.Language;

    /// <summary>Lists the other languages of the site with the path of the variant and whether it exists already.</summary>
    internal async ValueTask<IReadOnlyList<TranslationTarget>> TargetsAsync(ContentItem source, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var configuration = site.Current;
        var from = LanguageOf(source);
        var targets = new List<TranslationTarget>();
        foreach (var language in configuration.Languages)
        {
            if (string.Equals(language.Tag, from, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var path = VariantPath(configuration, source.Path.Value, language);
            var exists = path is { } p && await store.GetAsync(p, ct).ConfigureAwait(false) is not null;
            targets.Add(new(language, path, exists));
        }

        return targets;
    }

    /// <summary>Prepares the confirmation. Nothing is sent to the provider.</summary>
    /// <returns>The preview, or a resource key naming why the choice is not possible.</returns>
    internal async ValueTask<(TranslationPreview? Preview, string? Error)> PrepareAsync(
        ContentItem source,
        string targetTag,
        string providerName,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (!await AllowedAsync(ct).ConfigureAwait(false))
        {
            return (null, "Denied");
        }

        var provider = Providers.FirstOrDefault(p => string.Equals(p.Name, providerName, StringComparison.Ordinal));
        var target = (await TargetsAsync(source, ct).ConfigureAwait(false)).FirstOrDefault(t =>
            string.Equals(t.Language.Tag, targetTag, StringComparison.OrdinalIgnoreCase)
        );
        if (provider is null || target is null)
        {
            return (null, "ChoiceInvalid");
        }

        if (!target.Available)
        {
            return (null, "VariantExists");
        }

        var keys = TranslatableKeys.Where(k => Value(source, k) is not null).ToArray();
        var document = TranslationDocument.Create([source.Title, .. keys.Select(k => Value(source, k)!)], source.Body);
        var segments = document.Segments;
        var words = segments.Sum(s => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length);
        return (
            new TranslationPreview(
                source,
                LanguageOf(source),
                target.Language,
                target.Path!.Value,
                provider,
                document,
                keys,
                segments.Count,
                segments.Sum(s => s.Length),
                words
            ),
            null
        );
    }

    /// <summary>
    /// The confirm action: sends the segments to the provider named in the preview and saves the result as a draft. This is the only place
    /// that calls a provider.
    /// </summary>
    internal async ValueTask<TranslationOutcome> ConfirmAsync(TranslationPreview preview, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(preview);
        ct.ThrowIfCancellationRequested();
        // Before any text leaves the system: a refused actor could not save the result either.
        if (!await AllowedAsync(ct).ConfigureAwait(false))
        {
            return new(null, "Denied");
        }

        // The variant may have been created since the preview; nothing is sent then.
        if (await store.GetAsync(preview.TargetPath, ct).ConfigureAwait(false) is not null)
        {
            return new(null, "VariantExists");
        }

        TranslationResult result;
        try
        {
            result = await preview
                .Provider.TranslateAsync(preview.Document.Segments, preview.SourceLanguage, preview.Target.Tag, ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return new(null, "ProviderError");
        }

        if (!result.Succeeded)
        {
            return new(null, "ProviderFailed", result.FailureReason);
        }

        if (result.Segments.Count != preview.SegmentCount || result.Segments.Any(s => s is null))
        {
            return new(null, "ProviderMismatch");
        }

        var translated = preview.Document.Reassemble(result.Segments);
        var source = preview.Source;
        var metadata = source
            .Metadata.Where(p => !DroppedKeys.Contains(p.Key, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(p => p.Key, p => p.Value);
        for (var i = 0; i < preview.FrontMatterKeys.Count; i++)
        {
            metadata[preview.FrontMatterKeys[i]] = translated.FrontMatterValues[i + 1];
        }

        var draft = new ContentItem
        {
            Id = ContentId.New(),
            Collection = source.Collection,
            Path = preview.TargetPath,
            Title = translated.FrontMatterValues[0],
            Date = source.Date,
            Draft = true,
            Order = source.Order,
            Metadata = metadata,
            Body = translated.Body,
            Language = preview.Target.Tag,
        };
        try
        {
            var saved = await mediator
                .SendAsync<SaveContent, ContentItem>(new SaveContent(draft, null), ct)
                .ConfigureAwait(false);
            return new(saved, null);
        }
        catch (ContentConflictException)
        {
            return new(null, "VariantExists");
        }
        catch (PermissionDeniedException)
        {
            return new(null, "Denied");
        }
        catch (ContentValidationException)
        {
            return new(null, "Invalid");
        }
    }

    private static string? Value(ContentItem item, string key) =>
        item.Metadata.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)).Value
            is string { Length: > 0 } text
        && !string.IsNullOrWhiteSpace(text)
            ? text
            : null;

    // The path of the variant of a language: a language folder of the source decides for folders, else the file suffix; any suffix of the
    // source is dropped, as one below a folder of another language is refused by the stores. The default
    // language has neither. Null when the path is not a Markdown file.
    internal static ContentPath? VariantPath(SiteConfiguration configuration, string path, SiteLanguage target)
    {
        string? folder = null;
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        if (
            slash > 0
            && configuration.Languages.FirstOrDefault(l =>
                string.Equals(l.Prefix, path[..slash], StringComparison.OrdinalIgnoreCase)
            )
                is { } inFolder
        )
        {
            folder = inFolder.Prefix;
            path = path[(slash + 1)..];
        }

        if (path.EndsWith(".md", StringComparison.Ordinal))
        {
            var stem = path[..^3];
            var dot = stem.LastIndexOf('.', StringComparison.Ordinal);
            if (
                dot > stem.LastIndexOf('/', StringComparison.Ordinal) + 1
                && configuration.Languages.Any(l =>
                    string.Equals(l.Prefix, stem[(dot + 1)..], StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                path = stem[..dot] + ".md";
            }
        }

        if (!path.EndsWith(".md", StringComparison.Ordinal))
        {
            return null;
        }

        var isDefault = string.Equals(target.Tag, configuration.Language, StringComparison.OrdinalIgnoreCase);
        var value =
            isDefault ? path
            : folder is not null ? $"{target.Prefix}/{path}"
            : string.Create(CultureInfo.InvariantCulture, $"{path[..^3]}.{target.Prefix}.md");
        return ContentPath.TryCreate(value, out var result) ? result : null;
    }
}
