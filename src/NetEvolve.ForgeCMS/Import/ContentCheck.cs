namespace NetEvolve.ForgeCMS.Import;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.ContentTypes;

/// <summary>The checks a new item has to pass before an import or a migration writes it, dry run included.</summary>
internal sealed class ContentCheck(ContentTypeRegistry? contentTypes, ISiteConfigurationProvider? site)
{
    // A validation message can quote a value of the source.
    private const int MaxLength = 500;

    /// <summary>Checks an item.</summary>
    /// <returns>What is wrong with the item; <see langword="null"/> when it may be written.</returns>
    public string? Problem(ContentItem item)
    {
        if (site?.Current is { } configuration)
        {
            // The rule of the stores: language folders count only for a site with several languages.
            var collection = configuration.IsMultilingual
                ? SiteLanguageDerivation.CollectionOf(configuration, configuration.Collections, item.Path.Value)
                : SiteLanguageDerivation.Match(configuration.Collections, item.Path.Value);
            if (collection?.Name != item.Collection)
            {
                return "The path is not inside the folder of a configured collection of the item.";
            }
        }

        if (contentTypes?.Validate(item) is not { Count: > 0 } errors)
        {
            return null;
        }

        var message =
            "The front matter does not match the content type: "
            + string.Join("; ", errors.Select(e => $"{e.Field}: {e.Message}"));
        return message.Length <= MaxLength ? message : message[..MaxLength];
    }
}
