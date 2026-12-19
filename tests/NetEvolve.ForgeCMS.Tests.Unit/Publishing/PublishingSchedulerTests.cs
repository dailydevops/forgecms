namespace NetEvolve.ForgeCMS.Tests.Unit.Publishing;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Publishing;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Messaging;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;
using NetEvolve.Pulse.Extensibility;

public sealed class PublishingSchedulerTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly ContentId IdA = ContentId.New();

    // Moves the clock by an hour right before the next timer is created: the instant at which a due time that was computed
    // from the clock a moment ago is waited for with a timer that starts from the clock as it is now.
    private sealed class AdvancingTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private int _armed;

        internal void AdvanceBeforeNextTimer() => Volatile.Write(ref _armed, 1);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 1)
            {
                Advance(TimeSpan.FromHours(1));
            }

            return base.CreateTimer(callback, state, dueTime, period);
        }
    }

    private readonly AdvancingTimeProvider _time = new(Start);
    private readonly ListLoggerProvider _logs = new();
    private readonly RecordingEventHandler<ContentChanged> _events = new();
    private readonly List<DateTimeOffset> _calls = [];
    private ServiceProvider? _provider;

    public async ValueTask DisposeAsync()
    {
        if (_provider is not null)
        {
            await Scheduler.StopAsync(CancellationToken.None);
            await _provider.DisposeAsync();
        }

        _logs.Dispose();
    }

    private PublishingScheduler Scheduler => _provider!.GetRequiredService<PublishingScheduler>();

    private static ScheduledChange Change(string path, bool isPublic = true) =>
        new(path == "docs/a.md" ? IdA : ContentId.New(), new ContentPath(path), isPublic);

    // A change is reported by the first evaluation that asks for it, as the index does; self-wake-ups of the service
    // (it raises events itself) therefore never report it twice.
    private static Func<ScheduledChange[]> Once(params ScheduledChange[] changed)
    {
        var taken = 0;
        return () => Interlocked.Exchange(ref taken, 1) == 0 ? changed : [];
    }

    private async Task StartAsync(Func<DateTimeOffset, ReEvaluation> script, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var index = ScriptedIndex.Create(at =>
        {
            lock (_calls)
            {
                _calls.Add(at);
            }

            return script(at);
        });
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<TimeProvider>(_time)
            .AddLogging(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace))
            .AddSingleton<ICmsAuthorizer>(FixedRightsAuthorizer.AllowAll)
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton<IContentStore>(new InMemoryContentStore())
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton(index)
            .AddSingleton<IEventHandler<ContentChanged>>(_events)
            .AddForgeCms()
            .UseTempAuditDirectory();
        _provider = services.BuildServiceProvider();
        await Scheduler.StartAsync(ct);
    }

    private int Calls
    {
        get
        {
            lock (_calls)
            {
                return _calls.Count;
            }
        }
    }

    private async Task UntilAsync(Func<bool> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            _ = await Assert.That(DateTime.UtcNow < deadline).IsTrue();
            await Task.Delay(10, ct);
        }
    }

    // Lets pending work finish, to show that nothing more happens.
    private static Task SettleAsync(CancellationToken ct) => Task.Delay(150, ct);

    [Test]
    public async Task DueInstantReachedWhileTheTimerIsCreated_IsEvaluatedAtOnce_NotAnHourLater(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var due = Start.AddHours(1);
        await StartAsync(
            at =>
            {
                if (at == Start)
                {
                    _time.AdvanceBeforeNextTimer();
                    return new ReEvaluation([], due);
                }

                return new ReEvaluation([], null);
            },
            ct
        );

        await UntilAsync(() => Calls == 2, ct);

        _ = await Assert.That(_calls[1]).IsEqualTo(due);
    }

    [Test]
    public async Task Start_EvaluatesAtOnce_AndRaisesOneEventPerChangedItem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var changes = Once(Change("docs/a.md"), Change("docs/b.md"));
        await StartAsync(_ => new ReEvaluation(changes(), null), ct);

        await UntilAsync(() => _events.Events.Count == 2, ct);
        await SettleAsync(ct);

        _ = await Assert.That(_calls[0]).IsEqualTo(Start);
        _ = await Assert.That(_events.Events.Select(e => e.Path.Value)).IsEquivalentTo(["docs/a.md", "docs/b.md"]);
        _ = await Assert.That(_events.Events.All(e => e.Kind == ChangeKind.Updated && e.SubjectId is null)).IsTrue();
        _ = await Assert.That(_events.Events.Single(e => e.Path.Value == "docs/a.md").ContentId).IsEqualTo(IdA);
    }

    [Test]
    public async Task AtTheDueInstant_EvaluatesAgain_AndPicksTheNextOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var first = Once(Change("docs/a.md"));
        var second = Once(Change("docs/b.md"));
        await StartAsync(
            at =>
                at < Start.AddMinutes(10) ? new ReEvaluation([], Start.AddMinutes(10))
                : at < Start.AddMinutes(30) ? new ReEvaluation(first(), Start.AddMinutes(30))
                : new ReEvaluation(second(), null),
            ct
        );
        await UntilAsync(() => Calls >= 1, ct);
        await SettleAsync(ct);

        _time.Advance(TimeSpan.FromMinutes(9));
        await SettleAsync(ct);
        _ = await Assert.That(_events.Events).IsEmpty();

        _time.Advance(TimeSpan.FromMinutes(1));
        await UntilAsync(() => _events.Events.Count == 1, ct);
        _time.Advance(TimeSpan.FromMinutes(19));
        await SettleAsync(ct);
        _ = await Assert.That(_events.Events.Count).IsEqualTo(1);

        _time.Advance(TimeSpan.FromMinutes(1));
        await UntilAsync(() => _events.Events.Count == 2, ct);

        _ = await Assert.That(_events.Events.Select(e => e.Path.Value)).IsEquivalentTo(["docs/a.md", "docs/b.md"]);
        _ = await Assert.That(_calls).Contains(Start.AddMinutes(10)).And.Contains(Start.AddMinutes(30));
    }

    [Test]
    public async Task ADueInstantFarAway_IsWaitedForInStepsOfAtMostOneDay(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await StartAsync(_ => new ReEvaluation([], Start.AddDays(100)), ct);
        await UntilAsync(() => Calls >= 1, ct);
        await SettleAsync(ct);
        var before = Calls;

        _time.Advance(TimeSpan.FromHours(23));
        await SettleAsync(ct);
        _ = await Assert.That(Calls).IsEqualTo(before);

        _time.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => Calls > before, ct);
        _ = await Assert.That(_calls[^1]).IsEqualTo(Start.AddHours(24));
    }

    [Test]
    public async Task NothingScheduled_WakesNoTimer_ButAContentChangeWakesTheService(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await StartAsync(_ => new ReEvaluation([], null), ct);
        await UntilAsync(() => Calls == 1, ct);

        _time.Advance(TimeSpan.FromDays(400));
        await SettleAsync(ct);
        _ = await Assert.That(Calls).IsEqualTo(1);

        await using var scope = _provider!.CreateAsyncScope();
        await scope
            .ServiceProvider.GetRequiredService<IMediator>()
            .PublishAsync(
                new ContentChanged
                {
                    ContentId = ContentId.New(),
                    Path = new ContentPath("docs/x.md"),
                    Kind = ChangeKind.Updated,
                },
                CancellationToken.None
            );
        await UntilAsync(() => Calls == 2, ct);
    }

    [Test]
    public async Task EachEvaluation_GetsTheCurrentInstant_AndAnItemHiddenAgainIsReported(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hidden = Once(Change("docs/a.md", isPublic: false));
        await StartAsync(
            at => at < Start.AddHours(1) ? new ReEvaluation([], Start.AddHours(1)) : new ReEvaluation(hidden(), null),
            ct
        );
        await UntilAsync(() => Calls >= 1, ct);
        await SettleAsync(ct);

        _time.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => _events.Events.Count == 1, ct);

        _ = await Assert.That(_calls).Contains(Start.AddHours(1));
        _ = await Assert.That(_events.Events.Single().Path.Value).IsEqualTo("docs/a.md");
    }

    [Test]
    public async Task AFailedEvaluation_IsLoggedAndRepeatedAfterThirtySeconds_WithoutStoppingTheHost(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var attempts = 0;
        var changes = Once(Change("docs/a.md"));
        await StartAsync(
            _ =>
                Interlocked.Increment(ref attempts) == 1
                    ? throw new InvalidOperationException("boom")
                    : new ReEvaluation(changes(), null),
            ct
        );
        await UntilAsync(() => _logs.Entries.Any(e => e.Level == LogLevel.Error), ct);
        await SettleAsync(ct);

        _time.Advance(TimeSpan.FromSeconds(29));
        await SettleAsync(ct);
        _ = await Assert.That(Calls).IsEqualTo(1);

        _time.Advance(TimeSpan.FromSeconds(1));
        await UntilAsync(() => _events.Events.Count == 1, ct);

        _ = await Assert.That(Scheduler.ExecuteTask!.IsCompleted).IsFalse();
    }

    [Test]
    public async Task Stop_EndsTheLoop_AndNoFurtherEvaluationHappens(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await StartAsync(_ => new ReEvaluation([], Start.AddMinutes(5)), ct);
        await UntilAsync(() => Calls >= 1, ct);
        await SettleAsync(ct);

        await Scheduler.StopAsync(CancellationToken.None);
        var calls = Calls;
        _time.Advance(TimeSpan.FromMinutes(10));
        await SettleAsync(ct);

        _ = await Assert.That(Calls).IsEqualTo(calls);
        _ = await Assert.That(Scheduler.ExecuteTask!.IsCompleted).IsTrue();
    }
}
