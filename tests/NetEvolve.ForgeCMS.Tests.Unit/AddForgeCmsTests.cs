namespace NetEvolve.ForgeCMS.Tests.Unit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class AddForgeCmsTests
{
    [Test]
    public async Task AddForgeCms_ReturnsBuilderWithSameServiceCollection()
    {
        var services = new ServiceCollection();

        var result = services.AddForgeCms().UseTempAuditDirectory();

        _ = await Assert.That(ReferenceEquals(result.Services, services)).IsTrue();
    }

    [Test]
    public async Task AddForgeCms_NullServices_Throws() =>
        _ = await Assert
            .That(() => ((IServiceCollection)null!).AddForgeCms().UseTempAuditDirectory())
            .Throws<ArgumentNullException>();

    [Test]
    public async Task AddForgeCms_WithoutDelegate_ResolvesDefaultOptions()
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms().UseTempAuditDirectory();

        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.DisableHtml).IsFalse();
    }

    [Test]
    public async Task AddForgeCms_WithDelegate_AppliesConfiguration()
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms(o => o.DisableHtml = true).UseTempAuditDirectory();

        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.DisableHtml).IsTrue();
    }
}
