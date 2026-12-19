namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.GitHub;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class GitHubRegistrationTests
{
    [Test]
    public async Task AddGitHub_RegistersThePluginTheDirectiveAndTheService(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.AddGitHub(["example-org/example-repo"]);
        using var configuration = new ConfigurationManager();
        configuration[GitHubExtensions.TokenKey] = "synthetic";
        _ = services.AddSingleton<IConfiguration>(configuration);
        using var provider = services.BuildServiceProvider();

        var registration =
            provider.GetRequiredService<NetEvolve.ForgeCMS.Abstractions.Plugins.ForgePluginRegistration>();
        var hosted = provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<GitHubRefreshService>();

        _ = await Assert.That(registration.Name).IsEqualTo("github");
        _ = await Assert.That(registration.Directives.Single().Name).IsEqualTo("github");
        _ = await Assert.That(hosted).HasSingleItem();
        _ = await Assert
            .That(provider.GetRequiredService<GitHubOptions>().Repositories)
            .IsEquivalentTo(["example-org/example-repo"]);
    }
}
