namespace NetEvolve.ForgeCMS.Abstractions.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Runs all matching <see cref="IModelEnricher{TModel}"/> instances over a slot model.</summary>
public interface IModelEnrichmentPipeline
{
    /// <summary>Applies the enrichers whose model type is the runtime type of <paramref name="model"/> or one of its base types, in registration order.</summary>
    /// <param name="model">The model to enrich.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The enriched model; <paramref name="model"/> itself when no enricher matches.</returns>
    ValueTask<ForgeModel> EnrichAsync(ForgeModel model, CancellationToken cancellationToken = default);
}
