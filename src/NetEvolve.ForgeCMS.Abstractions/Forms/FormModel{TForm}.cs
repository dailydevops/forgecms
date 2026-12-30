namespace NetEvolve.ForgeCMS.Abstractions.Forms;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Model of <see cref="FormTemplate{TForm}"/>. The template renders a <c>form</c> element that posts to
/// <see cref="ActionUrl"/> with three hidden fields: the antiforgery token, the signed timestamp and the honeypot, which must be
/// invisible to people (use the <c>hidden</c> attribute or a CSS class; the default content security policy blocks inline styles).
/// </summary>
/// <typeparam name="TForm">The form type registered with <c>AddForm</c>.</typeparam>
/// <param name="Form">The form instance: empty on a fresh page, filled with the submitted values after a failed validation.</param>
/// <param name="Errors">The messages by member name; the key <c>""</c> holds the messages of the form as a whole.</param>
/// <param name="ActionUrl">The site-relative address the form posts to.</param>
/// <param name="AntiforgeryFieldName">The name of the hidden field that carries <paramref name="AntiforgeryToken"/>.</param>
/// <param name="AntiforgeryToken">The antiforgery request token, new for every response.</param>
/// <param name="TimestampFieldName">The name of the hidden field that carries <paramref name="Timestamp"/>.</param>
/// <param name="Timestamp">The signed timestamp (an opaque string); render it unchanged.</param>
/// <param name="HoneypotFieldName">The name of the honeypot field; it is rendered empty and must stay empty.</param>
/// <param name="Succeeded"><see langword="true"/> on the page the visitor lands on after a successful submission: show a notice instead of the form.</param>
public sealed record FormModel<TForm>(
    TForm Form,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Errors,
    Uri ActionUrl,
    string AntiforgeryFieldName,
    string AntiforgeryToken,
    string TimestampFieldName,
    string Timestamp,
    string HoneypotFieldName,
    bool Succeeded
) : ForgeModel
    where TForm : class;
