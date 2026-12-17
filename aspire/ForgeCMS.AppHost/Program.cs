var builder = DistributedApplication.CreateBuilder(args);

// ForgeCms__ContentRoot is bound by the flat-file store (section ForgeCms, key ContentRoot).
_ = builder
    .AddDotnetProject(
        "sample",
        Path.GetFullPath(
            Path.Combine(builder.AppHostDirectory, "..", "..", "samples", "ForgeCMS.Sample", "ForgeCMS.Sample.csproj")
        )
    )
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development") // local orchestration only: enables the dev sign-in and health endpoints
    .WithEnvironment(
        "ForgeCms__ContentRoot",
        Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "samples", "ForgeCMS.Sample", "content"))
    );

builder.Build().Run();
