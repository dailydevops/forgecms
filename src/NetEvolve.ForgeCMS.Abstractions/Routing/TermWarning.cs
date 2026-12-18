namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>A problem found while building a <see cref="TermMap"/>.</summary>
/// <param name="Code">One of the term codes of <c>ContentDiagnosticCodes</c>.</param>
/// <param name="Message">The message; text from content is cleaned and cut.</param>
/// <param name="File">The content path of the file the problem belongs to.</param>
public sealed record TermWarning(string Code, string Message, string File)
{
    private readonly ContentDiagnosticArguments _arguments = ContentDiagnosticArguments.Empty;

    /// <summary>
    /// The named values behind <see cref="Message"/> (the term rows of the diagnostics documentation); empty when none
    /// are given.
    /// </summary>
    public ContentDiagnosticArguments Arguments
    {
        get => _arguments;
        init => _arguments = value ?? ContentDiagnosticArguments.Empty;
    }
}
