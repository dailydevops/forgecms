var builder = DistributedApplication.CreateBuilder(args);

// ForgeCms__ContentRoot is bound by the flat-file store (section ForgeCms, key ContentRoot).
var sample = builder
    .AddDotnetProject(
        "sample",
        Path.GetFullPath(
            Path.Combine(builder.AppHostDirectory, "..", "..", "samples", "ForgeCMS.Sample", "ForgeCMS.Sample.csproj")
        )
    )
    .WithEnvironment(
        "ForgeCms__ContentRoot",
        Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "samples", "ForgeCMS.Sample", "content"))
    );

// Local run mode only: the development sign-in must never be active in a published deployment.
if (builder.ExecutionContext.IsRunMode)
{
    _ = sample.WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development");
}

builder.Build().Run();
