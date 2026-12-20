namespace NetEvolve.ForgeCMS.Theme.Standard;

using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

/// <summary>
/// The fixed texts of the default theme in one language. The layout creates one instance from <c>SiteLayoutModel.Language</c>
/// and cascades it to every component; a component rendered alone (no cascade) uses <see cref="English"/>.
/// </summary>
internal sealed partial class ThemeTexts
{
    private static readonly ResourceManager Resources = new(typeof(ThemeTexts));

    /// <summary>The English texts, the fixed fallback.</summary>
    internal static ThemeTexts English { get; } = new(Resources, CultureInfo.InvariantCulture, null);

    private readonly ResourceManager _resources;
    private readonly CultureInfo _culture;
    private readonly ILogger? _logger;

    internal ThemeTexts(ResourceManager resources, CultureInfo culture, ILogger? logger)
    {
        _resources = resources;
        _culture = culture;
        _logger = logger;
    }

    /// <summary>Creates the texts for a BCP 47 tag; an unknown or invalid tag gives English.</summary>
    internal static ThemeTexts For(string? language, ILogger? logger = null) =>
        new(Resources, Resolve(language), logger);

    /// <summary>Resolves a tag to a culture; the resource lookup then falls back from <c>de-AT</c> to <c>de</c> to English.</summary>
    internal static CultureInfo Resolve(string? language)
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
    internal string this[string key]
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
    internal RenderFragment Format(string key, params object?[] arguments)
    {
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The theme text '{Key}' is missing in every language.")]
    private static partial void LogMissing(ILogger logger, string key);
}
