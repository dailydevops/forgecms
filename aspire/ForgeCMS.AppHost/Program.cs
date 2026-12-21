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

// ---- k6 load test (WP-222), a block of its own ----
// The resource never starts with the AppHost or the end-to-end tests: start it by hand from the dashboard. The script is
// mounted read-only from benchmarks/k6. It targets a sample that runs outside the AppHost (see benchmarks/README.md),
// because the AppHost declares no endpoint of the sample. K6:BaseUrl overrides the target.
// PLACEHOLDER: the owner supplies the tag and the digest of the grafana/k6 image on issue #62. Until then the resource
// refuses to start with a clear message. Do not invent values.
var k6ImageTag = "UNSET";
var k6ImageDigest = "UNSET";

var k6 = builder
    .AddContainer("k6", "grafana/k6")
    .WithImageTag(k6ImageTag)
    .WithImageSHA256(k6ImageDigest)
    .WithBindMount(
        Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "..", "benchmarks", "k6")),
        "/scripts",
        isReadOnly: true
    )
    .WithEnvironment("BASE_URL", builder.Configuration["K6:BaseUrl"] ?? "http://host.docker.internal:5080")
    .WithArgs("run", "/scripts/sample.js")
    .WithExplicitStart();

_ = builder.Eventing.Subscribe<BeforeResourceStartedEvent>(k6.Resource, (_, _) =>
    k6ImageTag == "UNSET" || k6ImageDigest == "UNSET"
        ? throw new InvalidOperationException(
            "The k6 image is not pinned: set k6ImageTag and k6ImageDigest in aspire/ForgeCMS.AppHost/Program.cs (values come from issue #62)."
        )
        : Task.CompletedTask
);

// ---- end of the k6 block ----

// ---- Nu HTML Checker (WP-223), a block of its own ----
// The resource never starts with the AppHost or the end-to-end tests: the quality tests (category Quality) start it through the
// Aspire testing API, or start it by hand from the dashboard. It answers on port 8888 (POST a page with ?out=json).
// Pinned by the owner on issue #63: ghcr.io/validator/validator, tag latest, with its digest. The guard below refuses to start
// the resource if a value is ever reset to the placeholder UNSET.
var htmlCheckerImageTag = "latest";
var htmlCheckerImageDigest = "sha256:337fe2ca0a192bc888ab8c06da6780c70b8cc0fa759d8c41e8601b7de67e3cdb";

var htmlChecker = builder
    .AddContainer("html-checker", "validator/validator")
    .WithImageRegistry("ghcr.io")
    .WithImageTag(htmlCheckerImageTag)
    .WithImageSHA256(htmlCheckerImageDigest)
    .WithHttpEndpoint(targetPort: 8888, name: "http")
    .WithExplicitStart();

_ = builder.Eventing.Subscribe<BeforeResourceStartedEvent>(htmlChecker.Resource, (_, _) =>
    htmlCheckerImageTag == "UNSET" || htmlCheckerImageDigest == "UNSET"
        ? throw new InvalidOperationException(
            "The Nu HTML Checker image is not pinned: set htmlCheckerImageTag and htmlCheckerImageDigest in aspire/ForgeCMS.AppHost/Program.cs (values come from issue #63)."
        )
        : Task.CompletedTask
);

// ---- end of the Nu HTML Checker block ----

builder.Build().Run();
