namespace NetEvolve.ForgeCMS.Abstractions.ContentTypes;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>The front matter of a content item does not match its content type.</summary>
public sealed class ContentValidationException : Exception
{
    /// <summary>Gets the path of the invalid item.</summary>
    public ContentPath Path { get; }

    /// <summary>Gets the errors, one per invalid field.</summary>
    public IReadOnlyList<ContentFieldError> Errors { get; } = [];

    /// <summary>Initializes a new instance of the <see cref="ContentValidationException"/> class.</summary>
    public ContentValidationException() { }

    /// <summary>Initializes a new instance of the <see cref="ContentValidationException"/> class.</summary>
    /// <param name="message">The message.</param>
    public ContentValidationException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="ContentValidationException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ContentValidationException(string message, Exception innerException)
        : base(message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="ContentValidationException"/> class.</summary>
    /// <param name="path">The path of the invalid item.</param>
    /// <param name="errors">The errors.</param>
    public ContentValidationException(ContentPath path, IReadOnlyList<ContentFieldError> errors)
        : base(
            $"Invalid front matter in '{path.Value}': "
                + string.Join(
                    "; ",
                    (errors ?? throw new ArgumentNullException(nameof(errors))).Select(e => $"{e.Field}: {e.Message}")
                )
        )
    {
        Path = path;
        Errors = errors;
    }
}
