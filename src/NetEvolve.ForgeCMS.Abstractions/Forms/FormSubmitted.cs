namespace NetEvolve.ForgeCMS.Abstractions.Forms;

using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Published after a form passed antiforgery, spam checks, validation and the captcha. The core stores nothing: a handler
/// decides what happens with the submission, for example sending a mail. A handler that fails is logged and the visitor still
/// sees success.
/// </summary>
public sealed record FormSubmitted : IEvent
{
    /// <summary>Gets the name the form was registered under with <c>AddForm</c>.</summary>
    public required string FormName { get; init; }

    /// <summary>Gets the validated form instance; its runtime type is the type registered for <see cref="FormName"/>.</summary>
    public required object Form { get; init; }

    /// <summary>Gets the time of the submission.</summary>
    public required DateTimeOffset SubmittedAt { get; init; }

    /// <inheritdoc/>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");

    /// <inheritdoc/>
    public string? CorrelationId { get; set; }

    /// <inheritdoc/>
    public string? CausationId { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset? PublishedAt { get; set; }
}
