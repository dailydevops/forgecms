namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

/// <summary>
/// Runs the one-time cold start of the sample site (AppHost build, sample build, image pulls, first HTTP 200) exactly once per
/// test run under its own budget. A slow or hanging cold start fails at this one place with a clear message, and the result is
/// cached so every later test fails fast instead of waiting out the budget again.
/// </summary>
internal sealed class ColdStart(TimeSpan budget, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly object _sync = new();
    private Task? _run;

    /// <summary>Runs <paramref name="warmUp"/> on the first call; later calls share its outcome (success or failure).</summary>
    internal Task EnsureAsync(Func<CancellationToken, Task> warmUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            _run ??= RunAsync(warmUp);
        }

        return _run.WaitAsync(cancellationToken);
    }

    private async Task RunAsync(Func<CancellationToken, Task> warmUp)
    {
        // The warm-up is deliberately not tied to the first test's token: it is shared by all tests.
        using var timeout = new CancellationTokenSource(budget, _timeProvider);
        var started = DateTimeOffset.UtcNow;
        Console.WriteLine($"E2E cold start: warming up the sample site, budget {budget}.");
        try
        {
            await warmUp(timeout.Token).ConfigureAwait(false);
            Console.WriteLine($"E2E cold start: finished in {DateTimeOffset.UtcNow - started}.");
        }
        catch (OperationCanceledException ex) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"The E2E cold start of the sample site (build, image pulls, first HTTP 200) did not finish within its budget of {budget}.",
                ex
            );
        }
    }
}
