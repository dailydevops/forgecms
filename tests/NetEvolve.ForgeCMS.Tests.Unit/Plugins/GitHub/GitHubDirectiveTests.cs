namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.GitHub;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Plugins;
using NetEvolve.ForgeCMS.Plugins.GitHub;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Theming;

public class GitHubDirectiveTests
{
    private static (BunitContext Context, GitHubSnapshot Snapshot, GitHubServiceTests.Sink Sink) Setup(
        params string[] allowed
    )
    {
        var context = new BunitContext();
        var snapshot = new GitHubSnapshot();
        var sink = new GitHubServiceTests.Sink();
        _ = context.Services.AddSingleton(new GitHubOptions([.. allowed]));
        _ = context.Services.AddSingleton(snapshot);
        _ = context.Services.AddSingleton(new GitHubDiagnostics(sink));
        return (context, snapshot, sink);
    }

    private static IRenderedComponent<DefaultGitHub> Render(BunitContext context, string repo) =>
        context.Render<DefaultGitHub>(p => p.Add(c => c.Model, new GitHubModel(repo)));

    [Test]
    public async Task Render_WithFigures_ShowsLabelledNumbersAndLanguage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, snapshot, _) = Setup("example-org/example-repo");
        using var _c = context;
        _ = snapshot.Set("example-org/example-repo", new GitHubFigures(1234567, 15, 7, "C#"));

        var cut = Render(context, "example-org/example-repo");

        _ = await Verify(cut.Markup, "html");
    }

    [Test]
    public async Task Render_NameMatchIsCaseInsensitive(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, snapshot, _) = Setup("Example-Org/Example-Repo");
        using var _c = context;
        _ = snapshot.Set("example-org/example-repo", new GitHubFigures(1, 2, 3, null));

        var cut = Render(context, "EXAMPLE-ORG/example-repo");

        _ = await Assert.That(cut.Markup).Contains("Stars: 1");
        _ = await Assert.That(cut.Markup).DoesNotContain("Language");
    }

    [Test]
    public async Task Render_EmptySnapshot_ShowsOnlyTheNameLink(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, _, sink) = Setup("example-org/example-repo");
        using var _c = context;

        var cut = Render(context, "example-org/example-repo");

        _ = await Verify(cut.Markup, "html");
        _ = await Assert.That(sink.All).IsEmpty();
    }

    [Test]
    public async Task Render_NotOnTheList_ShowsTheNameLinkAndReportsADiagnostic(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, snapshot, sink) = Setup("example-org/example-repo");
        using var _c = context;
        _ = snapshot.Set("other/repo", new GitHubFigures(9, 9, 9, "X"));

        var cut = Render(context, "other/repo");

        _ = await Assert.That(cut.Markup).Contains("https://github.com/other/repo");
        _ = await Assert.That(cut.Markup).DoesNotContain("Stars");
        var entry = await Assert.That(sink.All).HasSingleItem();
        _ = await Assert.That(entry!.Code).IsEqualTo(GitHubDiagnostics.NotAllowed);
        _ = await Assert.That(entry.Arguments.Values["name"]).IsEqualTo("other/repo");
    }

    [Test]
    public async Task Render_HostileName_IsPlainEncodedTextWithoutLink(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, _, sink) = Setup();
        using var _c = context;

        var cut = Render(context, "\"><script>alert(1)</script>/x");

        _ = await Assert.That(cut.Markup).DoesNotContain("<script");
        _ = await Assert.That(cut.Markup).DoesNotContain("href");
        _ = await Assert.That(sink.All.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Render_HostileLanguage_IsEncoded(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, snapshot, _) = Setup("a/b");
        using var _c = context;
        _ = snapshot.Set("a/b", new GitHubFigures(1, 1, 1, "<img src=x onerror=alert(1)>"));

        var cut = Render(context, "a/b");

        _ = await Assert.That(cut.Markup).DoesNotContain("<img");
        _ = await Assert.That(cut.Markup).Contains("&lt;img");
    }

    [Test]
    public async Task Render_EmptyName_RendersNothingHarmful(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (context, _, _) = Setup();
        using var _c = context;

        var cut = Render(context, "");

        _ = await Assert.That(cut.Markup).DoesNotContain("href");
    }

    [Test]
    public async Task Diagnostics_AreBounded(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sink = new GitHubServiceTests.Sink();
        var diagnostics = new GitHubDiagnostics(sink);

        for (var i = 0; i < 500; i++)
        {
            diagnostics.NotAllowedName($"o/r{i}");
        }

        _ = await Assert.That(sink.All.Count).IsLessThanOrEqualTo(GitHubDiagnostics.MaxEntries);
    }

    [Test]
    public async Task Diagnostics_WithoutASink_DoNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var diagnostics = new GitHubDiagnostics(null);

        diagnostics.NotAllowedName("a/b");
        diagnostics.FetchFailedFor("a/b", failing: true);

        _ = await Assert.That(diagnostics).IsNotNull();
    }

    [Test]
    public async Task Token_AppearsInNoOutput(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        const string token = "synthetic-token-value-123";
        var logs = new ListLogger();
        var sink = new GitHubServiceTests.Sink();
        var snapshot = new GitHubSnapshot();
        foreach (
            var respond in new Func<FakeHandler>[]
            {
                () => FakeHandler.Json("{}", System.Net.HttpStatusCode.Unauthorized),
                () => new FakeHandler((_, _) => throw new HttpRequestException("boom " + token)),
                () => FakeHandler.Json("x" + token),
                () => FakeHandler.Json(),
            }
        )
        {
            using var handler = respond();
            using var service = new GitHubRefreshService(
                ["a/b"],
                new GitHubClient(handler, token, TimeProvider.System),
                snapshot,
                new GitHubDiagnostics(sink),
                new NoInvalidator(),
                logs,
                (_, _) => throw new OperationCanceledException()
            );
            _ = await service.FetchAsync(["a/b"], cancellationToken);
        }

        using var context = new BunitContext();
        _ = context.Services.AddSingleton(new GitHubOptions(["a/b"]));
        _ = context.Services.AddSingleton(snapshot);
        _ = context.Services.AddSingleton(new GitHubDiagnostics(sink));
        var markup = Render(context, "a/b").Markup;

        var all =
            string.Join('\n', logs.Messages)
            + string.Join('\n', sink.All.Select(e => e.Message + string.Join(',', e.Arguments.Values.Values)))
            + markup;
        _ = await Assert.That(all).DoesNotContain(token);
        _ = await Assert.That(logs.Messages).IsNotEmpty();
    }

    private sealed class NoInvalidator : NetEvolve.ForgeCMS.Abstractions.Caching.ISiteCacheInvalidator
    {
        public Task InvalidateAllAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class ListLogger : ILogger<GitHubRefreshService>
    {
        internal List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Add(formatter(state, exception) + exception);
    }
}
