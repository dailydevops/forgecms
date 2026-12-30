namespace NetEvolve.ForgeCMS.Enrichers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model enricher registration on the ForgeCMS builder.</summary>
public static class ModelEnricherBuilderExtensions
{
    /// <summary>Registers <typeparamref name="TEnricher"/> for <typeparamref name="TModel"/> and all models derived from it. Enrichers run in registration order.</summary>
    /// <typeparam name="TModel">The model type; <see cref="ForgeModel"/> applies to every slot.</typeparam>
    /// <typeparam name="TEnricher">The enricher, resolved from the service provider per render.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddModelEnricher<TModel, TEnricher>(this IForgeCmsBuilder builder)
        where TModel : ForgeModel
        where TEnricher : class, IModelEnricher<TModel>
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddTransient<TEnricher>();
        builder.Services.TryAddScoped<IModelEnrichmentPipeline, ModelEnrichmentPipeline>();
        _ = builder.Services.AddSingleton(
            new ModelEnricherRegistration(typeof(TModel), (sp, model, ct) =>
                sp.GetRequiredService<TEnricher>().EnrichAsync((TModel)model, ct)
            )
        );
        return builder;
    }
}
