namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.GitHub;

using System.Net;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Caching;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Plugins.GitHub;

public class GitHubServiceTests
{
    private sealed class Invalidator : ISiteCacheInvalidator
    {
        internal int Calls { get; private set; }

        internal Exception? Failure { get; set; }

        internal Func<int>? SnapshotAtCall { get; set; }

        internal int SeenStars { get; private set; } = -1;

        public Task InvalidateAllAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            if (Failure is not null)
            {
                throw Failure;
            }

            SeenStars = SnapshotAtCall?.Invoke() ?? -1;
            return Task.CompletedTask;
        }
    }

    internal sealed class Sink : IContentDiagnosticsSink
    {
        internal List<ContentDiagnosticEntry> All { get; private set; } = [];

        internal Exception? Failure { get; set; }

        public void ReplaceForSource(
            string owner,
            string sourcePath,
            IReadOnlyCollection<ContentDiagnosticEntry> entries
        ) { }

        public void ReplaceAll(
            string owner,
            IReadOnlyCollection<ContentDiagnosticEntry> entries,
            int droppedByReporter = 0
        ) => All = Failure is null ? [.. entries] : throw Failure;

        public void NotifyIndexRebuilt() { }
    }

    private sealed class Rig : IDisposable
    {
        private readonly ILoggerFactory _loggers;

        internal Rig(Func<int, HttpResponseMessage> respond, int cycles, string[]? repos, string token)
        {
            var calls = 0;
            _loggers = LoggerFactory.Create(b => b.AddProvider(Log));
            Handler = new FakeHandler((_, _) => Task.FromResult(respond(Interlocked.Increment(ref calls))));
            Invalidator = new Invalidator { SnapshotAtCall = () => (int)(Snapshot.Get("a/b")?.Stars ?? -1) };
            Service = new GitHubRefreshService(
                repos ?? ["a/b"],
                new GitHubClient(Handler, token, TimeProvider.System),
                Snapshot,
                new GitHubDiagnostics(Sink),
                Invalidator,
                _loggers.CreateLogger<GitHubRefreshService>(),
                (d, ct) =>
                {
                    Delays.Add(d);
                    return Delays.Count > cycles ? throw new OperationCanceledException() : Task.CompletedTask;
                }
            );
        }

        internal ListLoggerProvider Log { get; } = new();
        internal GitHubRefreshService Service { get; }
        internal GitHubSnapshot Snapshot { get; } = new();
        internal Invalidator Invalidator { get; }
        internal Sink Sink { get; } = new();
        internal List<TimeSpan> Delays { get; } = [];
        internal FakeHandler Handler { get; }

        public void Dispose()
        {
            Service.Dispose();
            Handler.Dispose();
            _loggers.Dispose();
        }
    }

    private static Rig Create(
        Func<int, HttpResponseMessage> respond,
        int cycles,
        string[]? repos = null,
        string token = "synthetic-token"
    ) => new(respond, cycles, repos, token);

    private static HttpResponseMessage Ok(int stars = 120) =>
        FakeHandler.Reply(
            FakeHandler.Body.Replace(
                "120",
                stars.ToString(System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.Ordinal
            )
        );

    private static HttpResponseMessage Fail() => FakeHandler.Reply("{}", HttpStatusCode.InternalServerError);

    [Test]
    public async Task Run_FirstFetchSoonThenEverySixHours(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Ok(), cycles: 3);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert
            .That(rig.Delays)
            .IsEquivalentTo([
                GitHubRefreshService.InitialDelay,
                GitHubRefreshService.Interval,
                GitHubRefreshService.Interval,
                GitHubRefreshService.Interval,
            ]);
        _ = await Assert.That(GitHubRefreshService.Interval).IsEqualTo(TimeSpan.FromHours(6));
        _ = await Assert.That(GitHubRefreshService.InitialDelay).IsLessThanOrEqualTo(TimeSpan.FromMinutes(1));
        _ = await Assert.That(rig.Handler.Requests.Count).IsEqualTo(3);
    }

    [Test]
    public async Task Run_FailureRetriesAfterOneFiveFifteenMinutesThenBackToSixHours(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Fail(), cycles: 5);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert
            .That(rig.Delays)
            .IsEquivalentTo([
                GitHubRefreshService.InitialDelay,
                TimeSpan.FromMinutes(1),
                TimeSpan.FromMinutes(5),
                TimeSpan.FromMinutes(15),
                TimeSpan.FromHours(6),
                TimeSpan.FromMinutes(1),
            ]);
    }

    [Test]
    public async Task Run_SuccessAfterAFailure_BackToTheRhythmAndClearsTheWarning(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(n => n < 3 ? Fail() : Ok(), cycles: 3);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert
            .That(rig.Delays.Skip(1).Take(3))
            .IsEquivalentTo([TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromHours(6)]);
        _ = await Assert.That(rig.Sink.All).IsEmpty();
    }

    [Test]
    public async Task Run_KeepsFailing_ReportsADiagnosticWithTheNameAfterTheLastRetry(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Fail(), cycles: 4);

        await rig.Service.RunAsync(CancellationToken.None);

        var entry = await Assert.That(rig.Sink.All).HasSingleItem();
        _ = await Assert.That(entry!.Code).IsEqualTo(GitHubDiagnostics.FetchFailed);
        _ = await Assert.That(entry.Arguments.Values["name"]).IsEqualTo("a/b");
        _ = await Assert.That(entry.SourcePath).IsEmpty();
        _ = await Assert.That(entry.Line).IsNull();
    }

    [Test]
    public async Task Run_FailureKeepsTheLastKnownFigures(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(n => n == 1 ? Ok(55) : Fail(), cycles: 2);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert.That(rig.Snapshot.Get("a/b")!.Stars).IsEqualTo(55);
    }

    [Test]
    public async Task Run_InvalidatesOnlyAfterChangedFigures_AndAfterTheSnapshotIsUpdated(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(n => n <= 2 ? Ok(10) : Ok(11), cycles: 3);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert.That(rig.Invalidator.Calls).IsEqualTo(2);
        _ = await Assert.That(rig.Invalidator.SeenStars).IsEqualTo(11);
    }

    [Test]
    public async Task Run_FailureOnly_CallsNoInvalidation(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Fail(), cycles: 1);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert.That(rig.Invalidator.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Run_OnlyFetchesNamesOfTheAllowList(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Ok(), cycles: 1, repos: ["a/b", "c/d"]);

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert
            .That(rig.Handler.Requests.Select(r => r.RequestUri!.AbsolutePath))
            .IsEquivalentTo(["/repos/a/b", "/repos/c/d"]);
    }

    [Test]
    public async Task Run_Cancelled_Ends(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Ok(), cycles: 100);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await rig.Service.RunAsync(cts.Token);

        _ = await Assert.That(rig.Handler.Requests).IsEmpty();
    }

    [Test]
    public async Task Run_UnexpectedFetchError_FetchesTheRestRetriesAndNeverLogsTheToken(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(
            n => n == 1 ? throw new InvalidOperationException("detail synthetic-token") : Ok(),
            cycles: 2,
            repos: ["a/b", "c/d"]
        );

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert
            .That(rig.Handler.Requests.Select(r => r.RequestUri!.AbsolutePath))
            .IsEquivalentTo(["/repos/a/b", "/repos/c/d", "/repos/a/b"]);
        _ = await Assert.That(rig.Delays[1]).IsEqualTo(TimeSpan.FromMinutes(1));
        _ = await Assert
            .That(rig.Log.Entries.Any(e => e.Message.Contains("InvalidOperationException", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert
            .That(rig.Log.Entries.Any(e => e.Message.Contains("synthetic-token", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Run_InvalidationFails_TheNextRoundStillRuns(bool cancelled, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Ok(), cycles: 2);
        rig.Invalidator.Failure = cancelled ? new OperationCanceledException() : new InvalidOperationException();

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert.That(rig.Handler.Requests.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Run_InvalidTokenValue_RetriesAndNeverLogsTheToken(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Ok(), cycles: 2, token: "synthetic\ntoken");

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert.That(rig.Delays[1]).IsEqualTo(TimeSpan.FromMinutes(1));
        _ = await Assert.That(rig.Log.Entries.Any(e => e.Message.Contains("a/b", StringComparison.Ordinal))).IsTrue();
        _ = await Assert
            .That(rig.Log.Entries.Any(e => e.Message.Contains("synthetic", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task Run_ReportingTheFailureFails_TheNextRoundStillRuns(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var rig = Create(_ => Fail(), cycles: 5);
        rig.Sink.Failure = new InvalidOperationException();

        await rig.Service.RunAsync(CancellationToken.None);

        _ = await Assert.That(rig.Handler.Requests.Count).IsEqualTo(5);
        _ = await Assert.That(rig.Delays[4]).IsEqualTo(GitHubRefreshService.Interval);
        _ = await Assert
            .That(rig.Log.Entries.Any(e => e.Message.Contains("Reporting the failed", StringComparison.Ordinal)))
            .IsTrue();
    }
}
