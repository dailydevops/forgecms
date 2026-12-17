namespace NetEvolve.ForgeCMS.Tests.Unit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

public class AddForgeCmsTests
{
    [Test]
    public async Task AddForgeCms_ReturnsBuilderWithSameServiceCollection()
    {
        var services = new ServiceCollection();

        var result = services.AddForgeCms();

        _ = await Assert.That(ReferenceEquals(result.Services, services)).IsTrue();
    }

    [Test]
    public async Task AddForgeCms_NullServices_Throws() =>
        _ = await Assert.That(() => ((IServiceCollection)null!).AddForgeCms()).Throws<ArgumentNullException>();

    [Test]
    public async Task AddForgeCms_WithoutDelegate_ResolvesDefaultOptions()
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms();

        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.DisableHtml).IsFalse();
    }

    [Test]
    public async Task AddForgeCms_WithDelegate_AppliesConfiguration()
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms(o => o.DisableHtml = true);

        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.DisableHtml).IsTrue();
    }
}
