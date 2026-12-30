namespace NetEvolve.ForgeCMS.Tests.Unit.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class CardEnricher : IModelEnricher<PostCardModel>
{
    public async ValueTask<ForgeModel> EnrichAsync(PostCardModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Yield();
        return model.WithExtension(new EnrichmentTrace((model.GetExtension<EnrichmentTrace>()?.Value ?? "") + "C"));
    }
}
