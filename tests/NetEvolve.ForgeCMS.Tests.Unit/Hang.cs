namespace NetEvolve.ForgeCMS.Tests.Unit;

/// <summary>Waits for something that has to happen, without a time budget.</summary>
internal static class Hang
{
    /// <summary>Only ends a test whose event never comes; no test relies on anything happening within this time.</summary>
    internal static readonly TimeSpan Guard = TimeSpan.FromMinutes(5);

    /// <summary>Waits until <paramref name="condition"/> holds, for a state that raises no event.</summary>
    internal static async Task UntilAsync(Func<bool> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var deadline = DateTime.UtcNow + Guard;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The awaited state was never reached.");
            }

            await Task.Delay(10, ct);
        }
    }
}
