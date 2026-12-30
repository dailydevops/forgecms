namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

/// <summary>
/// The visitor-facing texts of a plugin in one language, read from the plugin's own resources (a neutral English <c>.resx</c>
/// plus one file per language, for example <c>.de.resx</c>). The page language reaches a component through its model
/// (for example <c>ConsentPlaceholderModel.Language</c>), never through the ambient culture. Using the helper is a recommendation, not a plugin rule.
/// Texts for the dashboard and admin stay on <c>IStringLocalizer</c>.
/// </summary>
/// <example>
/// <code>
/// private static readonly ResourceManager Resources = new(typeof(MyTexts));
/// var texts = ForgeTexts.For(Resources, Model.Language, logger);
/// &lt;p&gt;@texts.Format("Stars", count)&lt;/p&gt;
/// </code>
/// </example>
public sealed partial class ForgeTexts
{
    private readonly ResourceManager _resources;
    private readonly CultureInfo _culture;
    private readonly ILogger? _logger;

    /// <summary>Initializes a new instance of the <see cref="ForgeTexts"/> class.</summary>
    /// <param name="resources">The plugin's resources; the neutral file holds the English texts.</param>
    /// <param name="culture">The culture to look up; the lookup falls back to the parent culture and then to English.</param>
    /// <param name="logger">Receives a warning for a key missing in every language, or <see langword="null"/>.</param>
    public ForgeTexts(ResourceManager resources, CultureInfo culture, ILogger? logger)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(culture);
        _resources = resources;
        _culture = culture;
        _logger = logger;
    }

    /// <summary>Creates the English texts, the fixed fallback.</summary>
    /// <param name="resources">The plugin's resources.</param>
    /// <returns>The English texts.</returns>
    public static ForgeTexts English(ResourceManager resources) => new(resources, CultureInfo.InvariantCulture, null);

    /// <summary>Creates the texts for a BCP 47 tag; an unknown or invalid tag gives English.</summary>
    /// <param name="resources">The plugin's resources.</param>
    /// <param name="language">The BCP 47 tag, for example <c>de-AT</c>, or <see langword="null"/>.</param>
    /// <param name="logger">Receives a warning for a key missing in every language, or <see langword="null"/>.</param>
    /// <returns>The texts.</returns>
    public static ForgeTexts For(ResourceManager resources, string? language, ILogger? logger = null) =>
        new(resources, Resolve(language), logger);

    /// <summary>Resolves a tag to a culture; the resource lookup then falls back from <c>de-AT</c> to <c>de</c> to English.</summary>
    /// <param name="language">The BCP 47 tag, or <see langword="null"/>.</param>
    /// <returns>The culture, or the invariant culture for a missing or invalid tag.</returns>
    public static CultureInfo Resolve(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return CultureInfo.InvariantCulture;
        }

        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    /// <summary>Gets a text; a key missing in the language falls back to English, a key missing there shows the key name and logs a warning.</summary>
    /// <param name="key">The resource key.</param>
    /// <returns>The text, or the key name.</returns>
    public string this[string key]
    {
        get
        {
            var value = _resources.GetString(key, _culture) ?? _resources.GetString(key, CultureInfo.InvariantCulture);
            if (value is null)
            {
                if (_logger is not null)
                {
                    LogMissing(_logger, key);
                }

                return key;
            }

            return value;
        }
    }

    /// <summary>
    /// Gets a text with <c>{0}</c>-style placeholders. Arguments are encoded (a <see cref="RenderFragment"/> argument renders as given);
    /// numbers are written culture-invariant; the text itself comes from the resource files and is only escaped for <c>&amp; &lt; &gt;</c>.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="arguments">The values for <c>{0}</c>, <c>{1}</c>, and so on.</param>
    /// <returns>The fragment to render.</returns>
    public RenderFragment Format(string key, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var text = this[key];
        // The pieces are joined pairwise, so every sequence number is a literal.
        RenderFragment result = static _ => { };
        var position = 0;
        foreach (var match in Placeholder().EnumerateMatches(text))
        {
            if (match.Index > position)
            {
                result = Join(result, Markup(Escape(text.AsSpan(position, match.Index - position))));
            }

            var index = int.Parse(text.AsSpan(match.Index + 1, match.Length - 2), CultureInfo.InvariantCulture);
            if (index < arguments.Length)
            {
                result = Join(result, Argument(arguments[index]));
            }

            position = match.Index + match.Length;
        }

        return position < text.Length ? Join(result, Markup(Escape(text.AsSpan(position)))) : result;
    }

    private static RenderFragment Join(RenderFragment first, RenderFragment second) =>
        builder =>
        {
            builder.AddContent(0, first);
            builder.AddContent(1, second);
        };

    private static RenderFragment Markup(string markup) => builder => builder.AddMarkupContent(0, markup);

    private static RenderFragment Argument(object? argument) =>
        argument as RenderFragment
        ?? (builder => builder.AddContent(0, Convert.ToString(argument, CultureInfo.InvariantCulture)));

    private static string Escape(ReadOnlySpan<char> text) =>
        text.ToString()
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The plugin text '{Key}' is missing in every language.")]
    private static partial void LogMissing(ILogger logger, string key);
}
