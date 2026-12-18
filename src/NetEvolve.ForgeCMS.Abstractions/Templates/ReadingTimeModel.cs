namespace NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Model of <see cref="ReadingTime"/>.</summary>
public sealed record ReadingTimeModel : ForgeModel
{
    private readonly int _minutes;
    private readonly int _wordCount;

    /// <summary>Initializes a new instance of the <see cref="ReadingTimeModel"/> class.</summary>
    /// <param name="minutes">The estimated minutes, at least 1.</param>
    /// <param name="wordCount">The number of words, not negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public ReadingTimeModel(int minutes, int wordCount)
    {
        Minutes = minutes;
        WordCount = wordCount;
    }

    /// <summary>Gets the estimated minutes, at least 1; checked again on <see langword="with"/>.</summary>
    public int Minutes
    {
        get => _minutes;
        init =>
            _minutes =
                value >= 1
                    ? value
                    : throw new ArgumentOutOfRangeException(nameof(value), value, "Minutes must be at least 1.");
    }

    /// <summary>Gets the number of words, not negative.</summary>
    public int WordCount
    {
        get => _wordCount;
        init =>
            _wordCount =
                value >= 0
                    ? value
                    : throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        "The word count must not be negative."
                    );
    }
}
