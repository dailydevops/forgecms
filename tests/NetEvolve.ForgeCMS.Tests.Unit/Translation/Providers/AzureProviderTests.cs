namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Translation.Azure;
using TUnit.Assertions.Enums;

[UnitTest]
[InheritsTests]
public sealed class AzureProviderTests : TranslationProviderContractTests
{
    internal override string ExpectedName => "Azure Translator";

    internal override int MaxItemsPerBatch => 1000;

    internal override IEnumerable<(string, string, string, string)> LanguageCases =>
        [
            ("en", "de", "en", "de"),
            ("de-DE", "en-US", "de", "en"),
            ("en-GB", "pt-BR", "en", "pt"),
            ("en", "pt-PT", "en", "pt-pt"),
            ("fr", "zh-Hant", "fr", "zh-Hant"),
            ("en", "zh-CN", "en", "zh-Hans"),
            ("en", "zh-TW", "en", "zh-Hant"),
            ("en", "fr-CA", "en", "fr-ca"),
        ];

    internal override Dictionary<string, string?> Configuration =>
        new() { ["ForgeCms:Translation:Azure:ApiKey"] = FakeBackend.Secret };

    internal override FakeBackend CreateBackend() => new AzureBackend();

    internal override void RegisterBackend(IServiceCollection services, FakeBackend backend) =>
        _ = services
            .AddHttpClient(AzureTranslatorOptions.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => ((FakeHttpBackend)backend).Handler);

    internal override IForgeCmsBuilder AddProvider(IForgeCmsBuilder builder) => builder.AddAzureTranslation();

    [Test]
    public async Task Translate_SendsTheKeyAndRegionHeaders_ToTheTranslateEndpoint(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = Create(configure: c => c["ForgeCms:Translation:Azure:Region"] = "westeurope");

        _ = await harness.Provider.TranslateAsync(["Hello"], "en", "de", cancellationToken);

        var request = ((FakeHttpBackend)harness.Backend).LastRequest!;
        _ = await Assert
            .That(request.RequestUri!.ToString())
            .IsEqualTo(
                "https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&from=en&to=de&textType=plain"
            );
        _ = await Assert
            .That(request.Headers.GetValues("Ocp-Apim-Subscription-Key").Single())
            .IsEqualTo(FakeBackend.Secret);
        _ = await Assert
            .That(request.Headers.GetValues("Ocp-Apim-Subscription-Region").Single())
            .IsEqualTo("westeurope");
    }

    [Test]
    public async Task Translate_WithoutARegion_SendsNoRegionHeader(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = Create();

        _ = await harness.Provider.TranslateAsync(["Hello"], "en", "de", cancellationToken);

        _ = await Assert
            .That(((FakeHttpBackend)harness.Backend).LastRequest!.Headers.Contains("Ocp-Apim-Subscription-Region"))
            .IsFalse();
    }

    [Test]
    public async Task Translate_RespectsTheCharacterLimit_OfOneRequest(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var harness = Create();
        var input = Enumerable.Range(0, 30).Select(i => new string((char)('a' + (i % 26)), 4000)).ToArray();

        var result = await harness.Provider.TranslateAsync(input, "en", "de", cancellationToken);

        _ = await Assert.That(result.Succeeded).IsTrue();
        _ = await Assert.That(harness.Backend.Batches.All(b => b.Sum(s => s.Length) <= 50_000)).IsTrue();
        _ = await Assert
            .That(harness.Backend.Batches.SelectMany(b => b))
            .IsEquivalentTo(input, CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    public async Task Provider_WithoutAnApiKey_FailsStartupValidation(string? key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var exception = await Assert
            .That(() => Create(configure: c => c["ForgeCms:Translation:Azure:ApiKey"] = key))
            .Throws<OptionsValidationException>();

        _ = await Assert.That(exception!.Message).DoesNotContain(FakeBackend.Secret);
    }

    [Test]
    [Arguments("http://api.cognitive.microsofttranslator.com")]
    [Arguments("translator")]
    public async Task Provider_WithAnInvalidEndpoint_FailsStartupValidation(
        string address,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert
            .That(() => Create(configure: c => c["ForgeCms:Translation:Azure:Endpoint"] = address))
            .Throws<OptionsValidationException>();
    }
}
