namespace NetEvolve.ForgeCMS.Tests.Unit;

using Microsoft.Extensions.DependencyInjection;

public class AddForgeCmsTests
{
    [Test]
    public async Task AddForgeCms_ReturnsSameServiceCollection()
    {
        var services = new ServiceCollection();

        var result = services.AddForgeCms();

        _ = await Assert.That(ReferenceEquals(result, services)).IsTrue();
    }
}
