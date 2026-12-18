namespace NetEvolve.ForgeCMS.Abstractions.Audit;

using System.Globalization;

internal static class AuditText
{
    // Refuses, never repairs: a changed value would make the entry say something that did not happen.
    internal static string Require(string? value, int maxLength, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        return Check(value, maxLength, name);
    }

    internal static string? Optional(string? value, int maxLength, string name) =>
        value is null ? null : Require(value, maxLength, name);

    private static string Check(string value, int maxLength, string name)
    {
        if (value.Length > maxLength)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The value has at most {maxLength} characters."),
                name
            );
        }

        // Control characters include CR, LF and NEL; U+2028 and U+2029 end a line in other formats.
        if (value.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            throw new ArgumentException("The value must not contain control or line separator characters.", name);
        }

        return value;
    }
}
