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
// WithImageSHA256 takes the bare hash (Aspire adds "sha256:"); the local keeps the prefix so Renovate can update it.
var k6ImageTag = "latest";
var k6ImageDigest = "sha256:3d8e5c7f1d53ec59408c2ffbd9943602a0985ffcbd4a2430ec00f3ffca89796e";

var k6 = builder
    .AddContainer("k6", "grafana/k6")
    .WithImageTag(k6ImageTag)
    .WithImageSHA256(k6ImageDigest.Replace("sha256:", "", StringComparison.Ordinal))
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
    .WithImageSHA256(HtmlCheckerImage.Sha256(htmlCheckerImageDigest))
    .WithHttpEndpoint(targetPort: 8888, name: "http")
    .WithExplicitStart();

_ = builder.Eventing.Subscribe(
    htmlChecker.Resource,
    HtmlCheckerImage.StartGuard(htmlCheckerImageTag, htmlCheckerImageDigest)
);

// ---- end of the Nu HTML Checker block ----

// ---- Milestone 3 resources (WP-300), a block of its own ----
// They start with the AppHost. Nothing references them yet: the PostgreSQL store, the Azure Blob asset store and the Kroki
// plugin consume them in later work packages. The Kroki image is pinned like k6: the tag is informational, the digest wins.
// The content database of the PostgreSQL content store (WP-302).
_ = builder.AddPostgres("postgres").AddDatabase("content");

var floci = builder.AddFlociAzure("floci");
_ = floci.WithStorage("storage");

var krokiImageTag = "0.39.0";
var krokiImageDigest = "sha256:e60f29057e7446c709c200671b324903ea042bad8c0603580e7b546d18062a3e";

var kroki = builder
    .AddContainer("kroki", "yuzutech/kroki")
    .WithImageTag(krokiImageTag)
    .WithImageSHA256(krokiImageDigest.Replace("sha256:", "", StringComparison.Ordinal))
    .WithHttpEndpoint(targetPort: 8000, name: "http");

// The sample asks Kroki at http://kroki: this is the service discovery setting for that name (the container endpoint is proxied on the
// host). No WaitFor: the sample serves without Kroki and shows the diagram source.
_ = sample.WithEnvironment("services__kroki__http__0", kroki.GetEndpoint("http"));

// ---- end of the Milestone 3 block ----

builder.Build().Run();
