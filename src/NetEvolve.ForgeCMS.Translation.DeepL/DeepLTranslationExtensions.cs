namespace NetEvolve.ForgeCMS.Translation.DeepL;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>Registration of the DeepL translation provider.</summary>
public static class DeepLTranslationExtensions
{
    /// <summary>
    /// Registers the DeepL provider (<see cref="ITranslationProvider.Name"/> <c>DeepL</c>). The <see cref="DeepLOptions"/> are bound from the
    /// host configuration section <c>ForgeCms:Translation:DeepL</c> and validated when the host starts; the API key comes from there only.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddDeepLTranslation(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        _ = services.AddOptions<DeepLOptions>().BindConfiguration(DeepLOptions.SectionName).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DeepLOptions>, DeepLOptionsValidator>());
        _ = services.AddHttpClient(DeepLOptions.HttpClientName, (sp, client) =>
            client.Timeout = sp.GetRequiredService<IOptions<DeepLOptions>>().Value.Timeout
        );
        return builder.AddTranslationProvider<DeepLTranslationProvider>();
    }
}
