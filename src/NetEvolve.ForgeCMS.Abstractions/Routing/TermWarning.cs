namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>A problem found while building a <see cref="TermMap"/>.</summary>
/// <param name="Code">One of the term codes of <c>ContentDiagnosticCodes</c>.</param>
/// <param name="Message">The message; text from content is cleaned and cut.</param>
/// <param name="File">The content path of the file the problem belongs to.</param>
public sealed record TermWarning(string Code, string Message, string File);
