namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Reflection;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

/// <summary>Issue #600: a site start must not build the sample into the checkout while the tests run. No container runtime is needed.</summary>
public class SampleBuildTests
{
    [Test]
    public async Task UseBuiltSample_TurnsTheAppHostBuildIntoANoOp(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync(entryPoint, cancellationToken);

        E2ESite.UseBuiltSample(builder);

        var build = builder.Resources.Single(r => r.Name == "__dotnet-project-build");
        var context = new CommandLineArgsCallbackContext([], cancellationToken);
        foreach (var annotation in build.Annotations.OfType<CommandLineArgsCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        _ = await Assert.That(string.Join(' ', context.Args)).IsEqualTo("--version");
    }
}
