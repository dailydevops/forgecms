namespace NetEvolve.ForgeCMS.Tests.Unit.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class NavEnricher : IModelEnricher<NavigationModel>
{
    public ValueTask<ForgeModel> EnrichAsync(NavigationModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(model.WithExtension(new EnrichmentTrace("N")));
    }
}
