namespace NetEvolve.ForgeCMS.Translation.AI;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>Registration of the chat-client translation provider.</summary>
public static class AiTranslationExtensions
{
    /// <summary>
    /// Registers the provider that translates through the <see cref="IChatClient"/> the host registers
    /// (<see cref="ITranslationProvider.Name"/> <c>AI</c>). The <see cref="AiTranslationOptions"/> are bound from the host configuration
    /// section <c>ForgeCms:Translation:AI</c>; at host start it is checked that a chat client is registered. Credentials belong to the
    /// chat client and are configured by the host.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddAiTranslation(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        _ = services
            .AddOptions<AiTranslationOptions>()
            .BindConfiguration(AiTranslationOptions.SectionName)
            .ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<AiTranslationOptions>, AiTranslationOptionsValidator>()
        );
        return builder.AddTranslationProvider<AiTranslationProvider>();
    }
}
