namespace NetEvolve.ForgeCMS.Abstractions.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Attaches typed data to a slot model before the slot renders, through <see cref="ForgeModel.WithExtension{T}(T)"/>.</summary>
/// <typeparam name="TModel">The model type the enricher applies to; it also applies to every model derived from it.</typeparam>
public interface IModelEnricher<in TModel>
    where TModel : ForgeModel
{
    /// <summary>Enriches the model.</summary>
    /// <param name="model">The model to enrich.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The enriched copy of <paramref name="model"/>, of the same runtime type.</returns>
    ValueTask<ForgeModel> EnrichAsync(TModel model, CancellationToken cancellationToken = default);
}
