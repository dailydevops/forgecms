namespace NetEvolve.ForgeCMS.Admin.Translation;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>The result of <see cref="TranslationWorkflow.ConfirmAsync"/>: the saved draft, or a resource key and an optional reason of the provider.</summary>
internal sealed record TranslationOutcome(ContentItem? Saved, string? Error, string? Reason = null);
