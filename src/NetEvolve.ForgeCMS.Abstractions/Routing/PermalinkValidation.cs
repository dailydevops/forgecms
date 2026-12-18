namespace NetEvolve.ForgeCMS.Abstractions.Routing;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>The outcome of <see cref="IContentRouteIndex.ValidatePermalinkAsync"/>.</summary>
/// <param name="IsValid"><see langword="true"/> when the permalink would be accepted by indexing and claims no other address.</param>
/// <param name="Code">
/// <see langword="null"/> when valid; otherwise <c>InvalidPermalink</c> (the form rules failed) or
/// <c>PermalinkCollision</c> (another item claims the address), see <c>ContentDiagnosticCodes</c>.
/// </param>
/// <param name="Message">A short reason, plain text; <see langword="null"/> when valid. It may contain the permalink and must be cleaned by the caller before it is stored or logged.</param>
public sealed record PermalinkValidation(bool IsValid, string? Code, string? Message)
{
    private readonly ContentDiagnosticArguments _arguments = ContentDiagnosticArguments.Empty;

    /// <summary>
    /// The named values behind <see cref="Message"/> (the <c>InvalidPermalink</c> and <c>PermalinkCollision</c> rows of
    /// the diagnostics documentation), so that a consumer can build a localized text; empty when the index gives none.
    /// </summary>
    public ContentDiagnosticArguments Arguments
    {
        get => _arguments;
        init => _arguments = value ?? ContentDiagnosticArguments.Empty;
    }

    /// <summary>Gets the result of a valid permalink.</summary>
    public static PermalinkValidation Valid { get; } = new(true, null, null);
}
