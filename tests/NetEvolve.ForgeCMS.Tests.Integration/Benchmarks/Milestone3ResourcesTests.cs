namespace NetEvolve.ForgeCMS.Tests.Integration.Benchmarks;

using System.Reflection;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The AppHost builds with the Milestone 3 resources. They are only built here, never started (no container runtime is needed).</summary>
public class Milestone3ResourcesTests
{
    [Test]
    public async Task AppHost_Build_DeclaresPostgreSqlFlociAzureStorageAndKroki(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var model = await BuildModelAsync(cancellationToken);

        _ = await Assert.That(model.Resources.OfType<PostgresServerResource>().Any(r => r.Name == "postgres")).IsTrue();
        _ = await Assert
            .That(model.Resources.OfType<FlociAzureContainerResource>().Any(r => r.Name == "floci"))
            .IsTrue();
        var storage = model.Resources.OfType<FlociAzureStorageResource>().Single(r => r.Name == "storage");
        _ = await Assert.That(storage.Parent.Name).IsEqualTo("floci");
        _ = await Assert.That(model.Resources.OfType<ContainerResource>().Any(r => r.Name == "kroki")).IsTrue();
    }

    [Test]
    public async Task AppHost_Build_PinsKrokiImageToTagAndDigest(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var model = await BuildModelAsync(cancellationToken);
        var kroki = model.Resources.OfType<ContainerResource>().Single(r => r.Name == "kroki");
        var image = kroki.Annotations.OfType<ContainerImageAnnotation>().Single();

        _ = await Assert.That(image.Image).IsEqualTo("yuzutech/kroki");
        _ = await Assert
            .That(image.SHA256)
            .IsEqualTo("e60f29057e7446c709c200671b324903ea042bad8c0603580e7b546d18062a3e");
    }

    private static async Task<DistributedApplicationModel> BuildModelAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(entryPoint, cancellationToken);
        var app = await builder.BuildAsync(cancellationToken);
        return app.Services.GetRequiredService<DistributedApplicationModel>();
    }
}
