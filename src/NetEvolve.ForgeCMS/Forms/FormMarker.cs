namespace NetEvolve.ForgeCMS.Forms;

using System.Text.RegularExpressions;

/// <summary>The placeholder a form leaves in the cached page; it uses the dynamic slot prefix, so the page is never cached publicly.</summary>
internal static partial class FormMarker
{
    internal const string Prefix = "<!--forge:dynamic:form:";

    internal static string Of(string name) => $"{Prefix}{name}-->";

    /// <summary>Tells whether the page bytes hold a form placeholder.</summary>
    internal static bool IsPresent(ReadOnlySpan<byte> body) => body.IndexOf("<!--forge:dynamic:form:"u8) >= 0;

    [GeneratedRegex("<!--forge:dynamic:form:([A-Za-z0-9_-]+)-->", RegexOptions.CultureInvariant)]
    internal static partial Regex Pattern();

    /// <summary>Tells whether a form name is acceptable: letters, digits, <c>-</c> and <c>_</c>.</summary>
    internal static bool IsValidName(string name) =>
        name.Length is > 0 and <= 64 && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
