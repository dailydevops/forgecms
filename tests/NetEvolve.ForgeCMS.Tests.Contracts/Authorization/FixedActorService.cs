namespace NetEvolve.ForgeCMS.Tests.Contracts.Authorization;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>An <see cref="ICurrentActorService"/> for tests whose actor can be replaced.</summary>
public sealed class FixedActorService(CmsActor? actor = null) : ICurrentActorService
{
    /// <summary>Gets or sets the actor the service reports; <see langword="null"/> means no actor.</summary>
    public CmsActor? Actor { get; set; } = actor ?? new CmsActor("test-user");

    /// <summary>Gets or sets an exception the service throws instead of answering.</summary>
    public Exception? Failure { get; set; }

    /// <inheritdoc/>
    public ValueTask<CmsActor?> GetActorAsync(CancellationToken ct) =>
        Failure is null ? ValueTask.FromResult(Actor) : throw Failure;
}
