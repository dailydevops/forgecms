namespace NetEvolve.ForgeCMS.Messaging;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// The actor of a command together with the authorizer that answers for it. Resolving fails closed: without an
/// authorizer, without an actor, or when either one fails, the command is refused before it touches a store.
/// </summary>
internal sealed class CommandAccess
{
    private readonly ICmsAuthorizer _authorizer;

    private CommandAccess(CmsActor actor, ICmsAuthorizer authorizer)
    {
        Actor = actor;
        _authorizer = authorizer;
    }

    internal CmsActor Actor { get; }

    internal static async ValueTask<CommandAccess> ResolveAsync(
        ICmsAuthorizer? authorizer,
        ICurrentActorService? actors,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (authorizer is null)
        {
            throw new PermissionDeniedException("No authorizer is registered; writing commands are refused.");
        }

        if (actors is null)
        {
            throw new PermissionDeniedException("No actor service is registered; writing commands are refused.");
        }

        CmsActor? actor;
        try
        {
            actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            throw new PermissionDeniedException("The actor could not be determined.", ex);
        }

        return actor is null
            ? throw new PermissionDeniedException("No actor is known; writing commands are refused.")
            : new CommandAccess(actor, authorizer);
    }

    /// <summary>Asks whether the actor holds the right; an authorizer that fails answers no.</summary>
    internal async ValueTask<bool> HasAsync(CmsRight right, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return await _authorizer.HasPermissionAsync(Actor, right, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            throw new PermissionDeniedException(right, "The permission could not be checked.", ex);
        }
    }

    /// <summary>Requires the right.</summary>
    /// <exception cref="PermissionDeniedException">The actor does not hold the right.</exception>
    internal async ValueTask RequireAsync(CmsRight right, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await HasAsync(right, ct).ConfigureAwait(false))
        {
            throw Denied(right);
        }
    }

    internal static PermissionDeniedException Denied(CmsRight? right = null) =>
        new(right, "The command is not permitted for the current actor.");
}
