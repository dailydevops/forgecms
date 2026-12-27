namespace NetEvolve.ForgeCMS.Tests.Integration.Benchmarks;

using System.Reflection;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

/// <summary>The AppHost builds with the k6 resource. The resource is only built here, never started (no container runtime is needed).</summary>
public class K6ResourceTests
{
    [Test]
    public async Task AppHost_Build_DeclaresK6WithExplicitStartAndReadOnlyScript(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(entryPoint, cancellationToken);
        await using var app = await builder.BuildAsync(cancellationToken);

        var model = app.Services.GetRequiredService<DistributedApplicationModel>();
        var k6 = model.Resources.OfType<ContainerResource>().Single(r => r.Name == "k6");

        _ = await Assert.That(k6.Annotations.OfType<ExplicitStartupAnnotation>().Any()).IsTrue();
        var mount = k6.Annotations.OfType<ContainerMountAnnotation>().Single();
        _ = await Assert.That(mount.Target).IsEqualTo("/scripts");
        _ = await Assert.That(mount.IsReadOnly).IsTrue();
        _ = await Assert.That(File.Exists(Path.Combine(mount.Source!, "sample.js"))).IsTrue();
    }

    [Test]
    public async Task AppHost_Build_PinsK6ImageToTagAndDigest(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
        var builder = await DistributedApplicationTestingBuilder.CreateAsync(entryPoint, cancellationToken);
        await using var app = await builder.BuildAsync(cancellationToken);

        var model = app.Services.GetRequiredService<DistributedApplicationModel>();
        var k6 = model.Resources.OfType<ContainerResource>().Single(r => r.Name == "k6");
        var image = k6.Annotations.OfType<ContainerImageAnnotation>().Single();

        _ = await Assert.That(image.Image).IsEqualTo("grafana/k6");
        _ = await Assert
            .That(image.SHA256)
            .IsEqualTo("3d8e5c7f1d53ec59408c2ffbd9943602a0985ffcbd4a2430ec00f3ffca89796e");
    }
}
