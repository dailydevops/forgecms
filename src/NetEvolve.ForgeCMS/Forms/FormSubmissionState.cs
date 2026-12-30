namespace NetEvolve.ForgeCMS.Forms;

/// <summary>Scoped holder of the submission to render; empty on every other request.</summary>
internal sealed class FormSubmissionState
{
    internal FormSubmission? Current { get; set; }

    /// <summary>Gets the submission of the form <paramref name="name"/>, or <see langword="null"/>.</summary>
    internal FormSubmission? For(string name) => Current is { } current && current.Name == name ? current : null;
}
