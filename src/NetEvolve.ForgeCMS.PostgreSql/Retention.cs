namespace NetEvolve.ForgeCMS.PostgreSql;

using Microsoft.Extensions.Logging;
using Npgsql;

/// <summary>
/// Retention by whole calendar months in UTC, as the file stores apply it: everything before the first day of the current
/// month minus the configured months is deleted, on demand and on the first write of a new month.
/// </summary>
internal sealed partial class Retention
{
    private readonly int? _months;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly Func<DateOnly, CancellationToken, Task> _deleteBefore;

    // The month (year * 12 + month) of the last successful run.
    private volatile int _applied;

    public Retention(
        int? months,
        int maxMonths,
        TimeProvider time,
        ILogger logger,
        Func<DateOnly, CancellationToken, Task> deleteBefore
    )
    {
        if (months is { } value)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(months));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, maxMonths, nameof(months));
        }

        _months = months;
        _time = time;
        _logger = logger;
        _deleteBefore = deleteBefore;
    }

    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_months is not { } months)
        {
            return;
        }

        var now = _time.GetUtcNow().UtcDateTime;
        var firstKept = new DateOnly(now.Year, now.Month, 1).AddMonths(-months);
        await _deleteBefore(firstKept, cancellationToken).ConfigureAwait(false);
        _applied = (now.Year * 12) + now.Month;
    }

    // A failed run never fails the write; it is tried again with the next one.
    public async Task ApplyOnWriteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = _time.GetUtcNow().UtcDateTime;
        if (_months is null || _applied == (now.Year * 12) + now.Month)
        {
            return;
        }

        try
        {
            await ApplyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            LogFailed(_logger, ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The retention could not be applied; it is tried again with the next write."
    )]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
