namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Translation;
using NetEvolve.ForgeCMS.Translation.AI;
using NetEvolve.ForgeCMS.Translation.Azure;
using NetEvolve.ForgeCMS.Translation.DeepL;

public class TranslationProviderRegistrationTests
{
    [Test]
    public async Task AddingAllProviders_RegistersTheirNames(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var chatClient = new AiBackend();
        var services = new ServiceCollection();
        _ = services.AddLogging().AddHttpClient();
        _ = services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["ForgeCms:Translation:DeepL:ApiKey"] = "synthetic",
                        ["ForgeCms:Translation:Azure:ApiKey"] = "synthetic",
                    }
                )
                .Build()
        );
        _ = services.AddSingleton<IChatClient>(chatClient);
        _ = new TranslationProviderContractTests.Builder(services)
            .AddDeepLTranslation()
            .AddAzureTranslation()
            .AddAiTranslation()
            .AddDeepLTranslation();
        using var provider = services.BuildServiceProvider();

        var names = provider.GetServices<ITranslationProvider>().Select(p => p.Name).ToArray();

        _ = await Verify(names);
    }
}
