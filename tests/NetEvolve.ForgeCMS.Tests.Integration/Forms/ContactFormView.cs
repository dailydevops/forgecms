namespace NetEvolve.ForgeCMS.Tests.Integration.Forms;

using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Forms;

/// <summary>Renders <see cref="ContactForm"/> as plain markup, the way a theme would.</summary>
public sealed class ContactFormView : FormTemplate<ContactForm>
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var m = Model;
        static string E(string? v) => WebAttribute(v);
        var html = new StringBuilder();
        if (m.Succeeded)
        {
            _ = html.Append("<p id=\"form-contact\" class=\"sent\">Thanks.</p>");
        }
        else
        {
            _ = html.Append(
                    CultureInfo.InvariantCulture,
                    $"<form id=\"form-contact\" method=\"post\" action=\"{E(m.ActionUrl.ToString())}\">"
                )
                .Append(
                    CultureInfo.InvariantCulture,
                    $"<input type=\"hidden\" name=\"{E(m.AntiforgeryFieldName)}\" value=\"{E(m.AntiforgeryToken)}\">"
                )
                .Append(
                    CultureInfo.InvariantCulture,
                    $"<input type=\"hidden\" name=\"{E(m.TimestampFieldName)}\" value=\"{E(m.Timestamp)}\">"
                )
                .Append(
                    CultureInfo.InvariantCulture,
                    $"<input type=\"text\" name=\"{E(m.HoneypotFieldName)}\" value=\"\" hidden tabindex=\"-1\" autocomplete=\"off\">"
                );
            Field(html, m, "Name", m.Form.Name);
            Field(html, m, "Email", m.Form.Email);
            Field(html, m, "Message", m.Form.Message);
            Field(html, m, "Age", m.Form.Age?.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (m.Errors.TryGetValue(string.Empty, out var general))
            {
                foreach (var message in general)
                {
                    _ = html.Append(CultureInfo.InvariantCulture, $"<p class=\"form-error\">{E(message)}</p>");
                }
            }

            _ = html.Append("<button>Send</button></form>");
        }

        builder.AddMarkupContent(0, html.ToString());
    }

    private static string WebAttribute(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static void Field(StringBuilder html, FormModel<ContactForm> m, string name, string? value)
    {
        _ = html.Append(CultureInfo.InvariantCulture, $"<input name=\"{name}\" value=\"{WebAttribute(value)}\">");
        if (m.Errors.TryGetValue(name, out var messages))
        {
            _ = html.Append(CultureInfo.InvariantCulture, $"<ul data-errors=\"{name}\">");
            foreach (var message in messages)
            {
                _ = html.Append(CultureInfo.InvariantCulture, $"<li>{WebAttribute(message)}</li>");
            }

            _ = html.Append("</ul>");
        }
    }
}
