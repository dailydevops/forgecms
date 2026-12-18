namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

public class AuditDirectoryTestExtensionsTests
{
    [Test]
    public async Task Options_DefaultDataDirectory_IsNull() =>
        _ = await Assert.That(new ForgeCmsOptions().Audit.DataDirectory).IsNull();

    [Test]
    public async Task UseTempAuditDirectory_SetsDirectory_AndRemovesItOnDispose()
    {
        var provider = new ServiceCollection()
            .AddLogging()
            .AddForgeCms()
            .UseTempAuditDirectory()
            .Services.BuildServiceProvider();
        var path = provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.Audit.DataDirectory;
        _ = await Assert.That(path).IsNotNullOrWhiteSpace();
        _ = Directory.CreateDirectory(path!);

        await provider.DisposeAsync();

        _ = await Assert.That(Directory.Exists(path)).IsFalse();
    }

    [Test]
    public async Task UseTempAuditDirectory_KeepsExplicitDirectory()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddForgeCms(o => o.Audit.DataDirectory = "explicit")
            .UseTempAuditDirectory()
            .Services.BuildServiceProvider();

        _ = await Assert
            .That(provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value.Audit.DataDirectory)
            .IsEqualTo("explicit");
    }
}
