namespace NetEvolve.ForgeCMS.Tests.Unit;

using Microsoft.Extensions.DependencyInjection;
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
}
