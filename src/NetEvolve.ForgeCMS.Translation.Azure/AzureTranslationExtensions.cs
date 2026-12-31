namespace NetEvolve.ForgeCMS.Translation.Azure;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>Registration of the Azure Translator provider.</summary>
public static class AzureTranslationExtensions
{
    /// <summary>
    /// Registers the Azure Translator provider (<see cref="ITranslationProvider.Name"/> <c>Azure Translator</c>). The
    /// <see cref="AzureTranslatorOptions"/> are bound from the host configuration section <c>ForgeCms:Translation:Azure</c> and validated
    /// when the host starts; the key comes from there only.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddAzureTranslation(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        _ = services
            .AddOptions<AzureTranslatorOptions>()
            .BindConfiguration(AzureTranslatorOptions.SectionName)
            .ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<AzureTranslatorOptions>, AzureTranslatorOptionsValidator>()
        );
        _ = services.AddHttpClient(AzureTranslatorOptions.HttpClientName, (sp, client) =>
            client.Timeout = sp.GetRequiredService<IOptions<AzureTranslatorOptions>>().Value.Timeout
        );
        return builder.AddTranslationProvider<AzureTranslationProvider>();
    }
}
