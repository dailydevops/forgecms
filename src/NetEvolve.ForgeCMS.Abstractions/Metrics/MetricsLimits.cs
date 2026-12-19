namespace NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>The bounds of the metrics contract. Every store enforces the same values.</summary>
public static class MetricsLimits
{
    /// <summary>The longest key (a page address) in characters.</summary>
    public const int MaxKeyLength = 256;

    /// <summary>The largest number of distinct keys a store keeps per day; further keys are added to <see cref="CollectiveKey"/>.</summary>
    public const int MaxKeysPerDay = 5000;

    /// <summary>The largest number of days a query covers, and the largest number of days a store has to keep.</summary>
    public const int MaxDays = 400;

    /// <summary>
    /// The key of the collective row. It holds the page views of all keys beyond <see cref="MaxKeysPerDay"/>, so the
    /// total of a day stays right. It does not count towards <see cref="MaxKeysPerDay"/>, and a caller cannot use it
    /// as a key of its own.
    /// </summary>
    public const string CollectiveKey = "(other)";

    /// <summary>Checks that a key may be stored: not empty, at most <see cref="MaxKeyLength"/> characters, no control character, not <see cref="CollectiveKey"/>.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when the key is valid.</returns>
    public static bool IsValidKey(string? key) =>
        !string.IsNullOrEmpty(key)
        && key.Length <= MaxKeyLength
        && !string.Equals(key, CollectiveKey, StringComparison.Ordinal)
        && !key.Any(char.IsControl);
}
