namespace NetEvolve.ForgeCMS.Abstractions.ContentTypes;

/// <summary>A validation error of one front matter field.</summary>
/// <param name="Field">The property name of the content type, or an empty string for an error of the whole item.</param>
/// <param name="Message">The error message.</param>
public sealed record ContentFieldError(string Field, string Message);
