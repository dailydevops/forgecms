namespace NetEvolve.ForgeCMS.Tests.Unit.Forms;

using System.Net;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Forms;

/// <summary>Renders the values a theme gets for a form, so that a test can read them.</summary>
public sealed class ValidFormView : FormTemplate<ValidForm>
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var errors = string.Join(';', Model.Errors.Select(e => $"{e.Key}={string.Join(',', e.Value)}"));
        builder.AddMarkupContent(
            0,
            $"<form action=\"{Model.ActionUrl}\" data-ok=\"{Model.Succeeded}\" data-name=\"{WebUtility.HtmlEncode(Model.Form.Name)}\""
                + $" data-token=\"{Model.Timestamp}\" data-af=\"{Model.AntiforgeryToken}\" data-errors=\"{WebUtility.HtmlEncode(errors)}\"></form>"
        );
    }
}
