namespace NetEvolve.ForgeCMS.Admin.Content;

internal static class PreviewDelay
{
    internal static Task DelayAsync(TimeSpan delay, TimeProvider? time, CancellationToken ct) =>
        Task.Delay(delay, time ?? TimeProvider.System, ct);
}
