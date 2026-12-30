namespace NetEvolve.ForgeCMS.Abstractions.Settings;

/// <summary>The outcome of validating or saving one settings section: valid, or field messages.</summary>
public sealed class SettingsValidationResult
{
    /// <summary>The key under which messages that belong to the whole section (not to one field) are reported.</summary>
    public const string SectionKey = "";

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> NoErrors =
        new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>Gets the valid result.</summary>
    public static SettingsValidationResult Success { get; } = new(NoErrors);

    /// <summary>Gets the messages by field name; messages for the whole section use <see cref="SectionKey"/>. Empty when valid.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Errors { get; }

    /// <summary>Gets a value indicating whether there are no messages.</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>Initializes a new instance of the <see cref="SettingsValidationResult"/> class.</summary>
    /// <param name="errors">The messages by field name.</param>
    public SettingsValidationResult(IReadOnlyDictionary<string, IReadOnlyList<string>> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        Errors = errors;
    }
}
