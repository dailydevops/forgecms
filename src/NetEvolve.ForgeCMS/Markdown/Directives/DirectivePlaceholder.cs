namespace NetEvolve.ForgeCMS.Markdown.Directives;

/// <summary>A directive placeholder found in a rendered Markdown fragment.</summary>
/// <param name="Name">The directive name, for example <c>note</c>.</param>
/// <param name="Attributes">The decoded attributes by name; lookups are case-insensitive.</param>
/// <param name="InnerHtml">The rendered inner content; empty for the leaf form. It may contain nested placeholders.</param>
/// <param name="Start">The index of the placeholder's first character in the fragment.</param>
/// <param name="Length">The length of the whole placeholder, including its closing tag.</param>
public sealed record DirectivePlaceholder(
    string Name,
    IReadOnlyDictionary<string, string> Attributes,
    string InnerHtml,
    int Start,
    int Length
);
