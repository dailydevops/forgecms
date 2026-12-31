namespace NetEvolve.ForgeCMS.Settings;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Settings;

// ponytail: per-instance cache of 5 seconds plus invalidation on save through this process; a store changed by another process shows up after the time to live.
internal sealed partial class SiteSettingsAccessor<T>(
    SiteSettingsService service,
    IServiceProvider services,
    ILogger<SiteSettingsAccessor<T>> logger,
    TimeProvider time
) : ISiteSettings<T>
    where T : class, new()
{
    internal static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(5);

    private sealed record Entry(T Value, int Version, DateTimeOffset Expires);

    private Entry? _entry;

    public async ValueTask<T> GetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = time.GetUtcNow();
        var version = service.Version;
        if (_entry is { } cached && cached.Version == version && cached.Expires > now)
        {
            return cached.Value;
        }

        var defaults = (services.GetService(typeof(T)) as T) ?? new T();
        T value;
        try
        {
            var (resolved, error) = await service
                .ResolveAsync(typeof(T), defaults, cancellationToken)
                .ConfigureAwait(false);
            if (resolved is null)
            {
                LogInvalid(typeof(T).Name, error);
                value = defaults;
            }
            else
            {
                value = (T)resolved;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogUnreadable(ex, typeof(T).Name);
            value = defaults;
        }

        _entry = new Entry(value, version, now + TimeToLive);
        return value;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The stored settings of {SettingsType} are invalid, the defaults are used. {Error}"
    )]
    private partial void LogInvalid(string settingsType, string? error);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The settings of {SettingsType} cannot be read, the defaults are used."
    )]
    private partial void LogUnreadable(Exception exception, string settingsType);
}
