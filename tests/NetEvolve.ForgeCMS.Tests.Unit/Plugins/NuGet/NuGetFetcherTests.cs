namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.NuGet;

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Plugins.NuGet;
using NetEvolve.ForgeCMS.Tests.Unit.Search;

/// <summary>The schedule of the fetcher on a fake clock: no test waits in real time.</summary>
public sealed class NuGetFetcherTests : IAsyncDisposable
{
    private readonly RetryClock _clock = new(new DateTimeOffset(2027, 5, 1, 8, 0, 0, TimeSpan.Zero));
    private readonly CountingInvalidator _invalidator = new();
    private readonly SearchSink _sink = new();
    private readonly NuGetSnapshot _snapshot = new();
    private readonly ServiceProvider _services;
    private readonly List<Func<HttpResponseMessage>> _answers = [];
    private int _calls;
    private NuGetFetcher? _fetcher;
    private FakeNuGetHandler? _handler;
    private HttpClient? _http;

    public NuGetFetcherTests() =>
        _services = new ServiceCollection().AddSingleton<IContentDiagnosticsSink>(_sink).BuildServiceProvider();

    public async ValueTask DisposeAsync()
    {
        if (_fetcher is not null)
        {
            await _fetcher.StopAsync(CancellationToken.None);
            _fetcher.Dispose();
        }

        _http?.Dispose();
        _handler?.Dispose();
        await _services.DisposeAsync();
    }

    private static HttpResponseMessage Ok(string version = "2.1.0") =>
        FakeNuGetHandler.Response(NuGetSamples.Response(version: version));

    private static HttpResponseMessage Failure() => FakeNuGetHandler.Response("{}", HttpStatusCode.ServiceUnavailable);

    private Task StartAsync(CancellationToken ct, params string[] ids)
    {
        ct.ThrowIfCancellationRequested();
        _handler = new FakeNuGetHandler(
            (_, _) =>
            {
                var answer = _answers[Math.Min(_calls, _answers.Count - 1)];
                _calls++;
                return Task.FromResult(answer());
            }
        );
        _fetcher = new NuGetFetcher(
            new NuGetClient(_http = new HttpClient(_handler, disposeHandler: false), TimeProvider.System),
            NuGetPackageIds.Create(ids),
            _snapshot,
            new NuGetDiagnostics(_services),
            _invalidator,
            _clock,
            NullLogger<NuGetFetcher>.Instance
        );
        return _fetcher.StartAsync(CancellationToken.None);
    }

    /// <summary>Moves the clock by <paramref name="by"/> and waits until the service waits for the next timer.</summary>
    private async Task StepAsync(TimeSpan by, int timersAfter, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _clock.Advance(by);
        await _clock.WaitForTimersAsync(timersAfter, ct);
    }

    [Test]
    public async Task Start_FetchesShortlyAfterStartNotBefore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok());

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        _ = await Assert.That(_calls).IsEqualTo(0);

        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);

        _ = await Assert.That(_calls).IsEqualTo(1);
        _ = await Assert.That(_snapshot.Get("Synthetic.Package")).IsEqualTo(new NuGetFigures(1234567, "2.1.0"));
    }

    [Test]
    public async Task Fetch_ChangedFigures_DropTheCachedPagesOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok());

        await StartAsync(ct, "Synthetic.Package", "Other.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);

        _ = await Assert.That(_invalidator.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task Fetch_UnchangedFigures_CallNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok());

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        await StepAsync(NuGetFetcher.Interval, 3, ct);

        _ = await Assert.That(_calls).IsEqualTo(2);
        _ = await Assert.That(_invalidator.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task Fetch_EverySixHours_PicksUpNewFiguresAndDropsAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok("2.1.0"));
        _answers.Add(() => Ok("2.2.0"));

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        await StepAsync(NuGetFetcher.Interval - TimeSpan.FromSeconds(1), 2, ct);
        _ = await Assert.That(_calls).IsEqualTo(1);
        await StepAsync(TimeSpan.FromSeconds(1), 3, ct);

        _ = await Assert.That(_calls).IsEqualTo(2);
        _ = await Assert.That(_snapshot.Get("Synthetic.Package")!.LatestVersion).IsEqualTo("2.2.0");
        _ = await Assert.That(_invalidator.Calls).IsEqualTo(2);
    }

    [Test]
    public async Task Failure_RetriesAfterOneFiveAndFifteenMinutesThenBackToSixHours(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(Failure);

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        _ = await Assert.That(_calls).IsEqualTo(1);

        await StepAsync(TimeSpan.FromMinutes(1), 3, ct);
        _ = await Assert.That(_calls).IsEqualTo(2);
        await StepAsync(TimeSpan.FromMinutes(5), 4, ct);
        _ = await Assert.That(_calls).IsEqualTo(3);
        await StepAsync(TimeSpan.FromMinutes(15), 5, ct);
        _ = await Assert.That(_calls).IsEqualTo(4);
        await StepAsync(NuGetFetcher.Interval, 6, ct);

        _ = await Assert.That(_calls).IsEqualTo(5);
        _ = await Assert.That(_invalidator.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Failure_AfterTheRetries_IsReportedWithTheIdAndNoFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(Failure);

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        await StepAsync(TimeSpan.FromMinutes(1), 3, ct);
        await StepAsync(TimeSpan.FromMinutes(5), 4, ct);
        _ = await Assert.That(_sink.Entries).IsEmpty();
        await StepAsync(TimeSpan.FromMinutes(15), 5, ct);

        var entry = _sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(NuGetDiagnostics.FetchFailedCode);
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.SourcePath).IsEmpty();
        _ = await Assert.That(entry.Line).IsNull();
        _ = await Assert.That(entry.Message).Contains("Synthetic.Package");
        _ = await Assert.That(entry.Arguments.Values["package"]).IsEqualTo("Synthetic.Package");
    }

    [Test]
    public async Task Failure_KeepsTheLastKnownFigures_AndTheWarningGoesWhenItWorksAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok());
        _answers.Add(Failure);
        _answers.Add(Failure);
        _answers.Add(Failure);
        _answers.Add(Failure);
        _answers.Add(() => Ok("3.0.0"));

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        await StepAsync(NuGetFetcher.Interval, 3, ct);
        await StepAsync(TimeSpan.FromMinutes(1), 4, ct);
        await StepAsync(TimeSpan.FromMinutes(5), 5, ct);
        await StepAsync(TimeSpan.FromMinutes(15), 6, ct);

        _ = await Assert.That(_snapshot.Get("Synthetic.Package")!.LatestVersion).IsEqualTo("2.1.0");
        _ = await Assert.That(_sink.Entries.Count).IsEqualTo(1);

        await StepAsync(NuGetFetcher.Interval, 7, ct);

        _ = await Assert.That(_snapshot.Get("Synthetic.Package")!.LatestVersion).IsEqualTo("3.0.0");
        _ = await Assert.That(_sink.Entries).IsEmpty();
    }

    [Test]
    public async Task Stop_BeforeTheFirstFetch_IsNotAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok());

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await _fetcher!.StopAsync(CancellationToken.None);

        _ = await Assert.That(_calls).IsEqualTo(0);
    }

    [Test]
    public async Task UnexpectedFetchError_FetchesTheRestAndRetries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => throw new InvalidOperationException("synthetic"));
        _answers.Add(() => Ok());

        await StartAsync(ct, "Broken.Package", "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        _ = await Assert.That(_calls).IsEqualTo(2);
        _ = await Assert.That(_snapshot.Get("Synthetic.Package")).IsNotNull();
        await StepAsync(TimeSpan.FromMinutes(1), 3, ct);

        _ = await Assert.That(_calls).IsEqualTo(3);
        _ = await Assert.That(_fetcher!.ExecuteTask!.IsCompleted).IsFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidationFails_TheNextRoundStillRuns(bool cancelled, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(() => Ok());
        _invalidator.Failure = cancelled ? new OperationCanceledException() : new InvalidOperationException();

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        await StepAsync(NuGetFetcher.Interval, 3, ct);

        _ = await Assert.That(_calls).IsEqualTo(2);
        _ = await Assert.That(_fetcher!.ExecuteTask!.IsCompleted).IsFalse();
    }

    [Test]
    public async Task ReportingTheFailureFails_TheNextRoundStillRuns(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _answers.Add(Failure);
        _sink.Failure = new InvalidOperationException();

        await StartAsync(ct, "Synthetic.Package");
        await _clock.WaitForTimersAsync(1, ct);
        await StepAsync(NuGetFetcher.InitialDelay, 2, ct);
        await StepAsync(TimeSpan.FromMinutes(1), 3, ct);
        await StepAsync(TimeSpan.FromMinutes(5), 4, ct);
        await StepAsync(TimeSpan.FromMinutes(15), 5, ct);
        await StepAsync(NuGetFetcher.Interval, 6, ct);

        _ = await Assert.That(_calls).IsEqualTo(5);
        _ = await Assert.That(_fetcher!.ExecuteTask!.IsCompleted).IsFalse();
    }
}
