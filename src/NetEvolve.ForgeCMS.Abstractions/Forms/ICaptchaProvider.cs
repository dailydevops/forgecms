namespace NetEvolve.ForgeCMS.Abstractions.Forms;

using Microsoft.AspNetCore.Http;

/// <summary>
/// Extension point for a captcha service. Every registered provider is asked after the form validated; the submission
/// is accepted only when all of them accept it. The core ships no provider.
/// </summary>
public interface ICaptchaProvider
{
    /// <summary>Checks the captcha response that came with the submission.</summary>
    /// <param name="context">The request of the submission; the posted fields are in <c>Request.Form</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the visitor passed the check.</returns>
    ValueTask<bool> VerifyAsync(HttpContext context, CancellationToken cancellationToken);
}
