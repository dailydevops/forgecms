namespace NetEvolve.ForgeCMS.Documents;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Routing;

internal static class ForgeCmsDocumentsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeDocuments(this IServiceCollection services)
    {
        _ = services.AddOptions<DocumentOptions>().ValidateOnStart();
        services.TryAddSingleton<IValidateOptions<DocumentOptions>, DocumentOptionsValidator>();
        services.TryAddSingleton<DocumentRegistry>();
        return services;
    }

    /// <summary>Registers a document. An invalid registration stops the start.</summary>
    internal static IServiceCollection AddForgeDocument(this IServiceCollection services, DocumentDefinition document)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(document);

        _ = services.Configure<DocumentOptions>(o => o.Definitions.Add(document));
        return services;
    }

    private sealed class DocumentOptionsValidator(ReservedPathPolicy reserved) : IValidateOptions<DocumentOptions>
    {
        public ValidateOptionsResult Validate(string? name, DocumentOptions options)
        {
            var errors = DocumentRegistry.Validate(options, reserved);
            return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
        }
    }
}
