namespace NetEvolve.ForgeCMS.ReadingAids;

using System.Globalization;

/// <summary>Reads the front matter keys of the reading aids; a value that does not fit is reported, never thrown.</summary>
internal static class ReadingAidFields
{
    /// <summary>The longest series name.</summary>
    internal const int MaxSeriesNameLength = 100;

    internal static ShowTocField ShowToc(IReadOnlyDictionary<string, object?> metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (!metadata.TryGetValue("showToc", out var value))
        {
            return new(false, false);
        }

        return value switch
        {
            bool b => new(b, false),
            string s when bool.TryParse(s, out var parsed) => new(parsed, false),
            _ => new(false, true),
        };
    }

    internal static SeriesField Series(IReadOnlyDictionary<string, object?> metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        string? name = null;
        var nameInvalid = false;
        if (metadata.TryGetValue("series", out var rawName))
        {
            var text = (rawName as string)?.Trim();
            if (string.IsNullOrEmpty(text) || text.Length > MaxSeriesNameLength)
            {
                nameInvalid = true;
            }
            else
            {
                name = text;
            }
        }

        int? order = null;
        var orderInvalid = false;
        if (metadata.TryGetValue("seriesOrder", out var rawOrder))
        {
            order = rawOrder switch
            {
                int i => i,
                long l when l is >= int.MinValue and <= int.MaxValue => (int)l,
                string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) =>
                    parsed,
                _ => null,
            };
            orderInvalid = order is null;
        }

        // An invalid value means no series, never an error.
        return nameInvalid || orderInvalid
            ? new(null, null, nameInvalid, orderInvalid)
            : new(name, order, false, false);
    }
}
