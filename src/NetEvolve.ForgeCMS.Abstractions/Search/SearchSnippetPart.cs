namespace NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>
/// One piece of a snippet. The text is plain text, never markup: the theme encodes it and marks the pieces with
/// <paramref name="IsMatch"/> itself (for example with <c>&lt;mark&gt;</c>).
/// </summary>
/// <param name="Text">The plain text of the piece.</param>
/// <param name="IsMatch">Whether the piece is a match of a query term.</param>
public sealed record SearchSnippetPart(string Text, bool IsMatch);
