namespace NetEvolve.ForgeCMS.Variants;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Queues the variant generation of a created or replaced asset (the upload does not wait for it) and removes the variants
/// of a deleted one.
/// </summary>
internal sealed class VariantAssetHandler(IServiceScopeFactory scopes, VariantQueue queue) : IEventHandler<AssetChanged>
{
    public async Task HandleAsync(AssetChanged message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        if (VariantNaming.IsVariantPath(message.Path))
        {
            return;
        }

        if (message.Kind != ChangeKind.Deleted)
        {
            queue.Enqueue(new VariantJob(message.Path));
            return;
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await scope
                .ServiceProvider.GetRequiredService<VariantService>()
                .DeleteAsync(message.Path, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
