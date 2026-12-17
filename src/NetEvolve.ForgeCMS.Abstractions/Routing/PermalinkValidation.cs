namespace NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>The outcome of <see cref="IContentRouteIndex.ValidatePermalinkAsync"/>.</summary>
/// <param name="IsValid"><see langword="true"/> when the permalink would be accepted by indexing and claims no other address.</param>
/// <param name="Code">
/// <see langword="null"/> when valid; otherwise <c>InvalidPermalink</c> (the form rules failed) or
/// <c>PermalinkCollision</c> (another item claims the address), see <c>ContentDiagnosticCodes</c>.
/// </param>
/// <param name="Message">A short reason, plain text; <see langword="null"/> when valid. It may contain the permalink and must be cleaned by the caller before it is stored or logged.</param>
public sealed record PermalinkValidation(bool IsValid, string? Code, string? Message)
{
    /// <summary>Gets the result of a valid permalink.</summary>
    public static PermalinkValidation Valid { get; } = new(true, null, null);
}
