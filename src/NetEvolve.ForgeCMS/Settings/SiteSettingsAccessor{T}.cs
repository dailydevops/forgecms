namespace NetEvolve.ForgeCMS.Settings;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;

// ponytail: per-instance cache of 5 seconds plus invalidation on save through this process, on a configuration change event and on a reloaded configuration; a store changed by another process without such an event shows up after the time to live.
internal sealed partial class SiteSettingsAccessor<T>(
    SiteSettingsService service,
    ILogger<SiteSettingsAccessor<T>> logger,
    TimeProvider time
) : ISiteSettings<T>
    where T : class, new()
{
    internal static readonly TimeSpan TimeToLive = TimeSpan.FromSeconds(5);

    private sealed record Entry(T Value, int Version, SiteConfiguration? Configuration, DateTimeOffset Expires);

    private Entry? _entry;

    public async ValueTask<T> GetAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = time.GetUtcNow();
        var version = service.Version;
        SiteConfiguration? configuration = null;
        try
        {
            configuration = service.Configuration;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // For example not loaded yet; reading the values below reports that.
        }

        if (
            _entry is { } cached
            && cached.Version == version
            && ReferenceEquals(cached.Configuration, configuration)
            && cached.Expires > now
        )
        {
            return cached.Value;
        }

        var defaults = (T)service.DefaultsFor(typeof(T));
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

        _entry = new Entry(value, version, configuration, now + TimeToLive);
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
