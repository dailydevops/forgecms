namespace NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// Tells the core for whom the current command runs. The implementation reads the authentication of the current
/// request or circuit on the server; the actor never comes from a command field, a header or a form value.
/// </summary>
/// <remarks>
/// Register it as a scoped service. The call is asynchronous because the authentication state of an interactive
/// circuit is only available asynchronously. Fail closed: an implementation answers <see langword="null"/> when no
/// authenticated subject is known, also outside a request or circuit scope, and when it cannot decide. The core
/// refuses every writing command for a <see langword="null"/> answer, and also when the call throws.
/// </remarks>
public interface ICurrentActorService
{
    /// <summary>Gets the actor of the current scope.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The actor, or <see langword="null"/> when none is known.</returns>
    ValueTask<CmsActor?> GetActorAsync(CancellationToken ct);
}
