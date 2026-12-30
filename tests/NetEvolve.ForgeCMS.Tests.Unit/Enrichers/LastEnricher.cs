namespace NetEvolve.ForgeCMS.Tests.Unit.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class LastEnricher : IModelEnricher<ForgeModel>
{
    public ValueTask<ForgeModel> EnrichAsync(ForgeModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(
            model.WithExtension(new EnrichmentTrace((model.GetExtension<EnrichmentTrace>()?.Value ?? "") + "L"))
        );
    }
}
