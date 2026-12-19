namespace NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>Query for <see cref="IMetricsStore.ReadAsync"/>: an inclusive range of UTC days.</summary>
/// <param name="From">The first day.</param>
/// <param name="To">The last day; not before <paramref name="From"/>, and at most <see cref="MetricsLimits.MaxDays"/> days in total.</param>
public sealed record MetricsQuery(DateOnly From, DateOnly To)
{
    /// <summary>Checks the range.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="From"/> is after <see cref="To"/>, or the range covers more than <see cref="MetricsLimits.MaxDays"/> days.</exception>
    public void Validate()
    {
        if (From > To)
        {
            throw new ArgumentOutOfRangeException(nameof(To), "The range ends before it starts.");
        }

        if (To.DayNumber - From.DayNumber >= MetricsLimits.MaxDays)
        {
            throw new ArgumentOutOfRangeException(nameof(To), "The range covers too many days.");
        }
    }
}
