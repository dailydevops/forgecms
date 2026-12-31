namespace NetEvolve.ForgeCMS.Abstractions.Translation;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Registers translation providers on the ForgeCMS builder.</summary>
public static class TranslationBuilderExtensions
{
    /// <summary>
    /// Registers a translation provider as a singleton; the container creates it, so it may take services such as an
    /// <c>HttpClient</c> or the host configuration. Several providers can be registered; the admin lets the user choose.
    /// Registering the same type twice has no further effect.
    /// </summary>
    /// <typeparam name="TProvider">The provider type.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddTranslationProvider<TProvider>(this IForgeCmsBuilder builder)
        where TProvider : class, ITranslationProvider
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ITranslationProvider, TProvider>());
        return builder;
    }
}
