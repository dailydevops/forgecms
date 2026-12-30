namespace NetEvolve.ForgeCMS.Forms;

/// <summary>What a failed submission leaves for the page that is rendered again in the same request.</summary>
/// <param name="Name">The form name.</param>
/// <param name="Form">The form instance with the submitted values.</param>
/// <param name="Errors">The messages by member name.</param>
/// <param name="Token">The token of the first rendering: the minimum fill time keeps counting from there.</param>
internal sealed record FormSubmission(
    string Name,
    object Form,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Errors,
    string Token
);
