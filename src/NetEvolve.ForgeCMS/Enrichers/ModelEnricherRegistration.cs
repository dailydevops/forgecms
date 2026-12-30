namespace NetEvolve.ForgeCMS.Enrichers;

using NetEvolve.ForgeCMS.Abstractions.Templates;

internal sealed record ModelEnricherRegistration(
    Type ModelType,
    Func<IServiceProvider, ForgeModel, CancellationToken, ValueTask<ForgeModel>> Run
);
