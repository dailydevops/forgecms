namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using Microsoft.Extensions.Time.Testing;

/// <summary>Helpers shared by the link check tests.</summary>
internal static class ProbeHarness
{
    /// <summary>Runs an operation and lets it finish while advancing the fake clock, which drives the waits of the host plan and the time limits.</summary>
    internal static async Task<T> DriveAsync<T>(
        Func<Task<T>> start,
        FakeTimeProvider time,
        TimeSpan step,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var task = start();
        var guard = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow > guard)
            {
                throw new TimeoutException("The driven task did not finish.");
            }

            time.Advance(step);
            await Task.Delay(5, ct);
        }

        return await task;
    }

    internal static async Task DriveAsync(
        Func<Task> start,
        FakeTimeProvider time,
        TimeSpan step,
        CancellationToken ct
    ) =>
        _ = await DriveAsync(
            async () =>
            {
                await start();
                return true;
            },
            time,
            step,
            ct
        );
}
