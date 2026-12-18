namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using System.Text;

internal static class XmlText
{
    /// <summary>Removes characters that are invalid in XML 1.0: control characters other than tab, LF and CR, U+FFFE, U+FFFF and unpaired surrogates.</summary>
    internal static string Clean(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        StringBuilder? builder = null;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            var valid = true;
            var pair = false;
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                pair = true;
            }
            else if (char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF' || (c < ' ' && c is not ('\t' or '\n' or '\r')))
            {
                valid = false;
            }

            if (!valid)
            {
                builder ??= new StringBuilder(value.Length).Append(value, 0, i);
                continue;
            }

            _ = builder?.Append(c);
            if (pair)
            {
                i++;
                _ = builder?.Append(value[i]);
            }
        }

        return builder?.ToString() ?? value;
    }

    internal static IReadOnlyList<string> CleanAll(IReadOnlyList<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return [.. values.Select(Clean)];
    }
}
