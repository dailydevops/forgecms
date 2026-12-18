namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>The effective, clamped values of <see cref="ExternalLinkCheckOptions"/>.</summary>
internal sealed record ExternalLinkCheckSettings(
    bool Enabled,
    TimeSpan Interval,
    TimeSpan RequestTimeout,
    int MaxConcurrency,
    TimeSpan MinHostInterval,
    int MaxLinksPerRun,
    TimeSpan SuccessCacheDuration,
    TimeSpan FailureCacheDuration
)
{
    /// <summary>Clamps the options; <paramref name="warn"/> gets the option name and the value used for every clamped value.</summary>
    internal static ExternalLinkCheckSettings From(ExternalLinkCheckOptions o, Action<string, string> warn)
    {
        var minute = TimeSpan.FromMinutes(1);
        var month = TimeSpan.FromDays(30);
        return new(
            o.Enabled,
            Clamp(o.Interval, TimeSpan.FromHours(1), TimeSpan.FromDays(7), nameof(o.Interval), warn),
            Clamp(o.RequestTimeout, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(60), nameof(o.RequestTimeout), warn),
            Clamp(o.MaxConcurrency, 1, 16, nameof(o.MaxConcurrency), warn),
            Clamp(
                o.MinHostInterval,
                TimeSpan.FromSeconds(0.25),
                TimeSpan.FromSeconds(60),
                nameof(o.MinHostInterval),
                warn
            ),
            Clamp(o.MaxLinksPerRun, 1, 10_000, nameof(o.MaxLinksPerRun), warn),
            Clamp(o.SuccessCacheDuration, minute, month, nameof(o.SuccessCacheDuration), warn),
            Clamp(o.FailureCacheDuration, minute, month, nameof(o.FailureCacheDuration), warn)
        );
    }

    private static T Clamp<T>(T value, T min, T max, string name, Action<string, string> warn)
        where T : struct, IComparable<T>
    {
        var used =
            value.CompareTo(min) < 0 ? min
            : value.CompareTo(max) > 0 ? max
            : value;
        if (!EqualityComparer<T>.Default.Equals(used, value))
        {
            warn(name, used.ToString() ?? string.Empty);
        }

        return used;
    }
}
