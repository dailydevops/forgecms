namespace NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>The outcome of <see cref="ITranslationProvider.TranslateAsync"/>: translated segments or a failure reason.</summary>
public sealed record TranslationResult
{
    private TranslationResult(IReadOnlyList<string> segments, string? failureReason)
    {
        Segments = segments;
        FailureReason = failureReason;
    }

    /// <summary>Gets the translated segments, one per input segment in the same order; empty for a failure.</summary>
    public IReadOnlyList<string> Segments { get; }

    /// <summary>Gets the reason of a failure, or <see langword="null"/> for a success. It is shown to the user; it must not contain secrets.</summary>
    public string? FailureReason { get; }

    /// <summary>Gets a value indicating whether the translation succeeded.</summary>
    public bool Succeeded => FailureReason is null;

    /// <summary>Creates a successful result.</summary>
    /// <param name="segments">The translated segments.</param>
    /// <returns>The result.</returns>
    public static TranslationResult Success(IReadOnlyList<string> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        return new(segments, null);
    }

    /// <summary>Creates a failed result.</summary>
    /// <param name="reason">The reason, shown to the user.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    public static TranslationResult Failure(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new([], reason);
    }
}
