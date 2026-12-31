namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Translation;

public class TranslationBuilderExtensionsTests
{
    private sealed class Builder(IServiceCollection services) : IForgeCmsBuilder
    {
        public IServiceCollection Services { get; } = services;
    }

    [Test]
    public async Task AddTranslationProvider_RegistersSeveralProviders_AndIgnoresADuplicate(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        var builder = new Builder(services);

        var returned = builder
            .AddTranslationProvider<RegisteredProviderA>()
            .AddTranslationProvider<RegisteredProviderB>()
            .AddTranslationProvider<RegisteredProviderA>();

        using var provider = services.BuildServiceProvider();
        _ = await Assert.That(returned).IsSameReferenceAs(builder);
        _ = await Assert
            .That(provider.GetServices<ITranslationProvider>().Select(p => p.Name))
            .IsEquivalentTo(["A", "B"]);
    }

    [Test]
    public async Task AddTranslationProvider_WithNullBuilder_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert
            .That(() => TranslationBuilderExtensions.AddTranslationProvider<RegisteredProviderA>(null!))
            .Throws<ArgumentNullException>();
    }
}
