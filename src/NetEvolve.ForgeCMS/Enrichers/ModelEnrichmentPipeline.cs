namespace NetEvolve.ForgeCMS.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Templates;

internal sealed class ModelEnrichmentPipeline(
    IServiceProvider services,
    IEnumerable<ModelEnricherRegistration> registrations
) : IModelEnrichmentPipeline
{
    public async ValueTask<ForgeModel> EnrichAsync(ForgeModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        cancellationToken.ThrowIfCancellationRequested();

        var current = model;
        foreach (var registration in registrations)
        {
            if (registration.ModelType.IsInstanceOfType(current))
            {
                current = await registration.Run(services, current, cancellationToken).ConfigureAwait(false);
            }
        }

        return current;
    }
}
