namespace NetEvolve.ForgeCMS.Routing;

/// <summary>Makes request-controlled values safe for log messages: no control characters, limited length.</summary>
internal static class LogText
{
    private const int MaxLength = 200;

    /// <summary>Replaces control and line separator characters and cuts the value at 200 characters.</summary>
    internal static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var cut = value.Length > MaxLength;
        var text = cut ? value[..MaxLength] : value;
        var cleaned = string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = char.IsControl(c) || c is '\u2028' or '\u2029' ? '?' : c;
            }
        });
        return cut ? cleaned + "..." : cleaned;
    }
}
