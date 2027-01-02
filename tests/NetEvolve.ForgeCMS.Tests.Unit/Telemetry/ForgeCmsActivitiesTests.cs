namespace NetEvolve.ForgeCMS.Tests.Unit.Telemetry;

using System.Diagnostics;
using Markdig;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Telemetry;
using NetEvolve.ForgeCMS.Tests.Contracts.Telemetry;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

public sealed class ForgeCmsActivitiesTests : IDisposable
{
    private static readonly SiteConfiguration Site = new("Synthetic", new Uri("https://example.test/"), []);
    private static readonly SearchTarget Form = new(null, null, string.Empty);
    private const string ChildProcess = "FORGECMS_TEST_NO_ACTIVITY_LISTENER";

    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Test";

        public string ContentRootPath { get; set; } = "/";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class BrokenCache : HybridCache
    {
        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("The cache backend is down.");

        public override ValueTask SetAsync<T>(
            string key,
            T value,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => ValueTask.CompletedTask;

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }

    private sealed class ThrowingConfigurator : IMarkdownPipelineConfigurator
    {
        public void Configure(MarkdownPipelineBuilder builder) =>
            builder.DocumentProcessed += _ => throw new InvalidOperationException("synthetic parse failure");
    }

    private readonly ListLoggerProvider _logs = new();
    private readonly ServiceProvider _provider;
    private readonly ForgeCmsActivities _activities;

    public ForgeCmsActivitiesTests()
    {
        var services = new ServiceCollection().AddLogging(b => b.AddProvider(_logs)).AddForgeTracing();
        _ = services.AddHybridCache();
        _provider = services.BuildServiceProvider();
        _activities = _provider.GetRequiredService<ForgeCmsActivities>();
    }

    public void Dispose()
    {
        _activities.Dispose();
        _provider.Dispose();
        _logs.Dispose();
    }

    private ActivityCollector Listen(bool throwing = false) =>
        new(_provider.GetRequiredService<ActivitySourceFactory>(), throwing);

    private PageCache Cache(HybridCache? cache = null, TimeSpan? duration = null) =>
        new(
            cache ?? _provider.GetRequiredService<HybridCache>(),
            Options.Create(new ForgeCmsOptions { PageCacheDuration = duration }),
            new Environment(),
            NullLogger<PageCache>.Instance,
            null,
            _activities
        );

    private static string[] Results(ActivityCollector collector) =>
        [.. collector.Of("forgecms.page.cache").Select(a => (string)a.Tags["result"]!)];

    [Test]
    public async Task Source_HasTheDecidedNameVersionKindAndNoTagOutsideTheFixedSets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();

        _activities.Stop(_activities.Start("forgecms.page.render"), "not_found", "success");
        _activities.Stop(_activities.Start("forgecms.page.cache"), result: "hit");
        _activities.RecordRoot("forgecms.search.index.build", TimeSpan.FromSeconds(2), false);

        var seen = collector.Activities;
        _ = await Assert.That(seen.Select(a => a.Source).Distinct()).IsEquivalentTo(["NetEvolve.ForgeCMS"]);
        _ = await Assert
            .That(seen.Select(a => a.Version).Distinct())
            .IsEquivalentTo([typeof(ForgeCmsActivities).Assembly.GetName().Version?.ToString()]);
        _ = await Assert.That(seen.All(a => a.Kind == ActivityKind.Internal)).IsTrue();
        _ = await Assert
            .That(seen.SelectMany(a => a.Tags.Keys).Distinct())
            .IsEquivalentTo(["target", "outcome", "result"]);
    }

    // The HTML report of TUnit listens to every source, so "nobody listens" exists only in a process without it: the test
    // starts itself once more with the report switched off and does the assertions there.
    [Test]
    public async Task WithoutAListener_NoActivityIsCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (System.Environment.GetEnvironmentVariable(ChildProcess) is null)
        {
            await RunWithoutListenersAsync(nameof(WithoutAListener_NoActivityIsCreated), ct);
            return;
        }

        var before = Activity.Current;
        Activity? inside = null;

        var started = _activities.Start("forgecms.page.render");
        _ = await Cache()
            .GetOrRenderAsync(
                Form,
                Site,
                _ =>
                {
                    inside = Activity.Current;
                    return new([1]);
                },
                ct
            );

        _ = await Assert.That(started).IsNull();
        _ = await Assert.That(ReferenceEquals(inside, before)).IsTrue();

        // Control: the same source does create one as soon as somebody listens.
        using var collector = Listen();
        using var heard = _activities.Start("forgecms.page.render");
        _ = await Assert.That(heard).IsNotNull();
    }

    private static async Task RunWithoutListenersAsync(string test, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList =
            {
                "exec",
                typeof(ForgeCmsActivitiesTests).Assembly.Location,
                "--treenode-filter",
                $"/*/*/{nameof(ForgeCmsActivitiesTests)}/{test}",
            },
        };
        start.Environment[ChildProcess] = "1";
        start.Environment["TUNIT_DISABLE_HTML_REPORTER"] = "true";

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        // A filter that matches nothing is a non-zero exit code too.
        _ = await Assert.That(process.ExitCode).IsEqualTo(0).Because(await output + await error);
    }

    [Test]
    public async Task SearchBuild_IsARootSpanWithABackDatedStartAndTheOutcome(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var observer = new ActivitySearchIndexObserver(_activities);
        var before = DateTime.UtcNow;

        observer.BuildFinished(10, TimeSpan.FromSeconds(30), true);
        observer.BuildFinished(0, TimeSpan.FromSeconds(1), false);
        observer.ItemsApplied(5);

        var spans = collector.Of("forgecms.search.index.build");
        _ = await Assert.That(spans.Count).IsEqualTo(2);
        _ = await Assert.That(spans.All(s => s.ParentSpanId is null)).IsTrue();
        _ = await Assert.That(spans[0].StartUtc).IsLessThan(before.AddSeconds(-29));
        _ = await Assert.That(spans[0].Tags["outcome"]).IsEqualTo("success");
        _ = await Assert.That(spans[0].Status).IsEqualTo(ActivityStatusCode.Unset);
        _ = await Assert.That(spans[1].Tags["outcome"]).IsEqualTo("failure");
        _ = await Assert.That(spans[1].Status).IsEqualTo(ActivityStatusCode.Error);
        _ = await Assert.That(collector.Activities.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ThrowingListener_NeverReachesTheCaller_AndIsLoggedOncePerKind(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen(throwing: true);

        for (var i = 0; i < 3; i++)
        {
            _activities.Stop(_activities.Start("forgecms.page.render"), "content", "success");
        }

        var warnings = _logs.Entries.Where(e => e.Level == LogLevel.Warning).ToArray();
        _ = await Assert.That(warnings.Length).IsGreaterThan(0);
        _ = await Assert.That(warnings.Length).IsLessThanOrEqualTo(2);
        _ = await Assert.That(collector.Activities.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Cache_HasASpanPerRequest_WithTheResult(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var cache = Cache();

        _ = await cache.GetOrRenderAsync(Form, Site, _ => new([1]), ct);
        _ = await cache.GetOrRenderAsync(Form, Site, _ => new([1]), ct);
        _ = await cache.GetOrRenderAsync(new NotFoundTarget("/x"), Site, _ => new([1]), ct);
        _ = await Cache(duration: TimeSpan.Zero).GetOrRenderAsync(Form, Site, _ => new([1]), ct);

        _ = await Assert.That(Results(collector)).IsEquivalentTo(["miss", "hit", "bypass", "bypass"]);
        _ = await Assert.That(collector.Activities.All(a => a.Status == ActivityStatusCode.Unset)).IsTrue();
    }

    [Test]
    public async Task ACacheFailure_IsAnErrorSpanWithoutText_AndThePageIsStillRendered(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();

        var bytes = await Cache(new BrokenCache()).GetOrRenderAsync(Form, Site, _ => new([7]), ct);

        _ = await Assert.That(bytes).IsEquivalentTo(new byte[] { 7 });
        var span = collector.Of("forgecms.page.cache").Single();
        _ = await Assert.That(span.Tags["result"]).IsEqualTo("error");
        _ = await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        _ = await Assert.That(span.StatusDescription).IsNull();
        _ = await Assert.That(span.EventCount).IsEqualTo(0);
    }

    [Test]
    public async Task AFailingRender_EndsTheCacheSpanWithErrorAndNoText_AndRethrowsTheOriginal(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var original = new InvalidOperationException("synthetic render failure");

        var thrown = await Assert
            .That(async () => await Cache().GetOrRenderAsync(Form, Site, _ => throw original, ct))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(thrown).IsSameReferenceAs(original);
        var span = collector.Of("forgecms.page.cache").Single();
        _ = await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        _ = await Assert.That(span.StatusDescription).IsNull();
        _ = await Assert.That(span.EventCount).IsEqualTo(0);
        _ = await Assert.That(span.Tags.ContainsKey("error.type")).IsFalse();
    }

    [Test]
    public async Task ACancelledRender_IsNotAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();

        _ = await Assert
            .That(async () =>
                await Cache().GetOrRenderAsync(Form, Site, _ => throw new OperationCanceledException(), ct)
            )
            .Throws<OperationCanceledException>();

        _ = await Assert
            .That(collector.Of("forgecms.page.cache").Single().Status)
            .IsNotEqualTo(ActivityStatusCode.Error);
    }

    [Test]
    public async Task TheRenderFunction_RunsInsideTheCacheSpan(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        string? parent = null;

        _ = await Cache()
            .GetOrRenderAsync(
                Form,
                Site,
                _ =>
                {
                    parent = Activity.Current?.SpanId.ToString();
                    return new([1]);
                },
                ct
            );

        _ = await Assert.That(parent).IsEqualTo(collector.Of("forgecms.page.cache").Single().SpanId);
    }

    [Test]
    public async Task AThrowingListener_ChangesNeitherTheBytesNorTheFlowOfTheCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen(throwing: true);
        var cache = Cache();

        var first = await cache.GetOrRenderAsync(Form, Site, _ => new([5]), ct);
        var second = await cache.GetOrRenderAsync(Form, Site, _ => new([6]), ct);

        _ = await Assert.That(first).IsEquivalentTo(new byte[] { 5 });
        _ = await Assert.That(second).IsEquivalentTo(new byte[] { 5 });
    }

    private static ContentItem Item(string version) =>
        new()
        {
            Id = ContentId.New(),
            Collection = "posts",
            Path = new ContentPath("posts/a.md"),
            Title = "A",
            Body = "# Hi",
            Version = new ContentVersion(version),
        };

    private static ServiceProvider HostWith(bool failing = false)
    {
        var services = new ServiceCollection();
        _ = services.AddForgeCms().UseTempAuditDirectory();
        if (failing)
        {
            _ = services.AddSingleton<IMarkdownPipelineConfigurator>(new ThrowingConfigurator());
        }

        return services.BuildServiceProvider();
    }

    [Test]
    public async Task Markdown_HasASpanOnlyWhenWorkHappens_WithoutAnyTag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = HostWith();
        using var collector = new ActivityCollector(provider.GetRequiredService<ActivitySourceFactory>());
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();
        var item = Item("v1");

        _ = await renderer.RenderAsync(item, ct);
        _ = await renderer.RenderAsync(item, ct); // fragment cache hit: no work
        _ = await renderer.RenderAsync("# plain", ct);

        var spans = collector.Of("forgecms.markdown.parse");
        _ = await Assert.That(spans.Count).IsEqualTo(2);
        _ = await Assert.That(spans.All(s => s.Tags.Count == 0 && s.Kind == ActivityKind.Internal)).IsTrue();
    }

    [Test]
    public async Task AFailingMarkdownParse_IsAnErrorSpanWithoutText_AndTheOriginalExceptionIsThrown(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        using var provider = HostWith(failing: true);
        using var collector = new ActivityCollector(provider.GetRequiredService<ActivitySourceFactory>());
        var renderer = provider.GetRequiredService<IMarkdownRenderer>();

        var thrown = await Assert
            .That(async () => await renderer.RenderAsync("# x", ct))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(thrown!.Message).IsEqualTo("synthetic parse failure");
        var span = collector.Of("forgecms.markdown.parse").Single();
        _ = await Assert.That(span.Status).IsEqualTo(ActivityStatusCode.Error);
        _ = await Assert.That(span.StatusDescription).IsNull();
    }

    [Test]
    public async Task TheCoreRegistersTheSourceAndTheSearchObserver(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = HostWith();

        _ = await Assert.That(provider.GetService<ForgeCmsActivities>()).IsNotNull();
        _ = await Assert
            .That(provider.GetServices<ISearchIndexObserver>().Select(o => o.GetType()))
            .Contains(typeof(ActivitySearchIndexObserver));
    }
}
