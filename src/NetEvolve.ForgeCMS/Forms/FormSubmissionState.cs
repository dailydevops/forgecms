namespace NetEvolve.ForgeCMS.Forms;

/// <summary>Scoped holder of the submission to render; empty on every other request.</summary>
internal sealed class FormSubmissionState
{
    /// <summary>The <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/> key that marks a page rendered again after a form POST; it is no page view.</summary>
    internal static readonly object NotCounted = new();

    internal FormSubmission? Current { get; set; }

    /// <summary>Gets the submission of the form <paramref name="name"/>, or <see langword="null"/>.</summary>
    internal FormSubmission? For(string name) => Current is { } current && current.Name == name ? current : null;
}
