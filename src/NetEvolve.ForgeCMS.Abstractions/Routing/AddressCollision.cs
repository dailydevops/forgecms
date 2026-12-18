namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// An address a prospective item would claim that another item already serves or contests, as reported by
/// <see cref="IContentRouteIndex.GetProspectiveCollisionsAsync"/>.
/// </summary>
/// <param name="Address">
/// The contested address as indexing compares it (no trailing slash except the root). It is not necessarily a valid
/// permalink: a file name with a space gives such an address.
/// </param>
/// <param name="Code">
/// The diagnostic code indexing reports for the collision, see <c>ContentDiagnosticCodes</c>: <c>DuplicateRoute</c>
/// for the address the file has by its name alone, <c>PermalinkCollision</c> for the moved address of a page-local file.
/// </param>
/// <param name="Message">
/// A short reason, plain text. It contains the address, which comes from untrusted input, and must be cleaned by the
/// caller before it is stored or logged.
/// </param>
public sealed record AddressCollision(string Address, string Code, string Message)
{
    private readonly ContentDiagnosticArguments _arguments = ContentDiagnosticArguments.Empty;

    /// <summary>
    /// The named values behind <see cref="Message"/> (the <c>DuplicateRoute</c> and <c>PermalinkCollision</c> rows with
    /// kind <c>draft</c> or <c>draftFile</c> of the diagnostics documentation); empty when the index gives none.
    /// </summary>
    public ContentDiagnosticArguments Arguments
    {
        get => _arguments;
        init => _arguments = value ?? ContentDiagnosticArguments.Empty;
    }
}
