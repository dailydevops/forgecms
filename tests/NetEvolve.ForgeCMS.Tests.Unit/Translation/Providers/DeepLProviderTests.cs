namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Translation.DeepL;

[UnitTest]
[InheritsTests]
public sealed class DeepLProviderTests : TranslationProviderContractTests
{
    internal override string ExpectedName => "DeepL";

    internal override int MaxItemsPerBatch => 50;

    internal override IEnumerable<(string, string, string, string)> LanguageCases =>
        [
            ("en", "de", "EN", "DE"),
            ("de-DE", "en-US", "DE", "EN-US"),
            ("en-GB", "pt-BR", "EN", "PT-BR"),
            ("fr", "zh-Hant", "FR", "ZH-HANT"),
            ("en", "zh", "EN", "ZH-HANS"),
            ("en", "zh-TW", "EN", "ZH-HANT"),
        ];

    internal override Dictionary<string, string?> Configuration =>
        new() { ["ForgeCms:Translation:DeepL:ApiKey"] = FakeBackend.Secret };

    internal override FakeBackend CreateBackend() => new DeepLBackend();

    internal override void RegisterBackend(IServiceCollection services, FakeBackend backend) =>
        _ = services
            .AddHttpClient(DeepLOptions.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => ((FakeHttpBackend)backend).Handler);

    internal override IForgeCmsBuilder AddProvider(IForgeCmsBuilder builder) => builder.AddDeepLTranslation();

    [Test]
    public async Task Translate_SendsTheKeyInTheAuthorizationHeader_ToTheConfiguredEndpoint(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = Create(configure: c =>
            c["ForgeCms:Translation:DeepL:BaseUrl"] = "https://api-free.deepl.com"
        );

        _ = await harness.Provider.TranslateAsync(["Hello"], "en", "de", cancellationToken);

        var request = ((FakeHttpBackend)harness.Backend).LastRequest!;
        _ = await Assert.That(request.RequestUri!.ToString()).IsEqualTo("https://api-free.deepl.com/v2/translate");
        _ = await Assert.That(request.Method).IsEqualTo(HttpMethod.Post);
        _ = await Assert
            .That(request.Headers.Authorization!.ToString())
            .IsEqualTo($"DeepL-Auth-Key {FakeBackend.Secret}");
    }

    [Test]
    public async Task Translate_UsesTheProEndpoint_ByDefault(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = Create();

        _ = await harness.Provider.TranslateAsync(["Hello"], "en", "de", cancellationToken);

        _ = await Assert
            .That(((FakeHttpBackend)harness.Backend).LastRequest!.RequestUri!.ToString())
            .IsEqualTo("https://api.deepl.com/v2/translate");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    public async Task Provider_WithoutAnApiKey_FailsStartupValidation(string? key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var exception = await Assert
            .That(() => Create(configure: c => c["ForgeCms:Translation:DeepL:ApiKey"] = key))
            .Throws<OptionsValidationException>();

        _ = await Assert.That(exception!.Message).DoesNotContain(FakeBackend.Secret);
    }

    [Test]
    [Arguments("http://api.deepl.com")]
    [Arguments("api.deepl.com")]
    [Arguments("https://user:pass@api.deepl.com")]
    public async Task Provider_WithAnInvalidBaseUrl_FailsStartupValidation(
        string address,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert
            .That(() => Create(configure: c => c["ForgeCms:Translation:DeepL:BaseUrl"] = address))
            .Throws<OptionsValidationException>();
    }
}
