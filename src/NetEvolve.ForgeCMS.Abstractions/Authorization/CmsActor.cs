namespace NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>
/// The signed-in subject a command runs for. It carries only the stable subject identifier of the sign-in (for
/// example the <c>sub</c> claim), never a name or an e-mail address: the identifier ends up in content files and
/// events.
/// </summary>
public sealed record CmsActor
{
    /// <summary>The longest subject identifier in characters.</summary>
    public const int MaxSubjectIdLength = 256;

    /// <summary>Initializes a new instance of the <see cref="CmsActor"/> class.</summary>
    /// <param name="subjectId">The stable subject identifier; see <see cref="IsValidSubjectId"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="subjectId"/> is not valid.</exception>
    public CmsActor(string subjectId)
    {
        ArgumentException.ThrowIfNullOrEmpty(subjectId);
        if (!IsValidSubjectId(subjectId))
        {
            throw new ArgumentException(
                $"A subject identifier has at most {MaxSubjectIdLength} characters, none of them control or white-space characters.",
                nameof(subjectId)
            );
        }

        SubjectId = subjectId;
    }

    /// <summary>Gets the stable subject identifier.</summary>
    public string SubjectId { get; }

    /// <summary>Tells whether a text is a usable subject identifier: not empty, bounded, no control or white-space characters.</summary>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the text can be used as a subject identifier.</returns>
    public static bool IsValidSubjectId(string? value) =>
        !string.IsNullOrEmpty(value)
        && value.Length <= MaxSubjectIdLength
        && !value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c));
}
