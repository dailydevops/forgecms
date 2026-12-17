namespace NetEvolve.ForgeCMS.Abstractions.Preview;

using Microsoft.AspNetCore.Http;

/// <summary>
/// Decides whether the current request may see unpublished content (drafts). The core asks this contract and
/// never decides on its own.
/// </summary>
/// <remarks>
/// <para>
/// Fail closed: an implementation answers <see langword="true"/> only when it positively established that the
/// request is allowed. Every other case answers <see langword="false"/>: an anonymous request, a user who is not
/// permitted, a missing configuration or authentication setup, a missing dependency, and any failure while
/// deciding. When no implementation is registered, the caller must treat the answer as <see langword="false"/>
/// and keep every draft not found.
/// </para>
/// <para>
/// An implementation does not write to the response, does not challenge, does not redirect and does not sign
/// in. It does not throw for failures of the check itself; only cancellation through the caller's token
/// surfaces as <see cref="OperationCanceledException"/>. A decision is made per request and is never cached
/// across requests or users.
/// </para>
/// <para>
/// The authenticated user is read from <see cref="HttpContext.User"/>; the host must have run authentication
/// before the caller asks.
/// </para>
/// </remarks>
public interface IPreviewAuthorizer
{
    /// <summary>Answers whether the request may preview unpublished content.</summary>
    /// <param name="context">The current request. A <see langword="null"/> context answers <see langword="false"/>.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true"/> only when the request is explicitly permitted; otherwise <see langword="false"/>.</returns>
    ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct);
}
