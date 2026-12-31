namespace NetEvolve.ForgeCMS.Admin.Translation;

using Microsoft.Extensions.DependencyInjection;

internal static class ForgeCmsAdminTranslationServiceCollectionExtensions
{
    // Scoped: the workflow asks the scoped authorizer and actor service of the circuit.
    internal static IServiceCollection AddForgeAdminTranslation(this IServiceCollection services) =>
        services.AddScoped<TranslationWorkflow>();
}
