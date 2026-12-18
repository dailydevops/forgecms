namespace NetEvolve.ForgeCMS.Tests.Unit.Hosting;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class ForgeCmsBuilderChainingTests
{
    [Test]
    public async Task ExtensionOnBuilder_RegistersServiceAndReturnsBuilder()
    {
        var services = new ServiceCollection();
        var builder = services.AddForgeCms().UseTempAuditDirectory();

        var returned = builder.AddMarker();

        _ = await Assert.That(ReferenceEquals(returned, builder)).IsTrue();
        _ = await Assert.That(services.Any(d => d.ServiceType == typeof(string))).IsTrue();
    }
}
