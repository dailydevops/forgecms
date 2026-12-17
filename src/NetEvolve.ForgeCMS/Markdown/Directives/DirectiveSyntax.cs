namespace NetEvolve.ForgeCMS.Markdown.Directives;

/// <summary>Shared vocabulary of the directive placeholder and the rules for names.</summary>
internal static class DirectiveSyntax
{
    internal const string Tag = "forge-directive";
    internal const string AttributePrefix = "attr-";

    internal static bool IsValidName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty)
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '-')
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsValidAttributeName(ReadOnlySpan<char> name) =>
        !name.IsEmpty && char.IsAsciiLetter(name[0]) && IsValidName(name);
}
