namespace NetEvolve.ForgeCMS.Forms;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Options;

/// <summary>
/// Leaves the placeholder of a registered form in the page. The name comes from content: it is written only when it is a
/// registered form, which also keeps anything but letters, digits, <c>-</c> and <c>_</c> out of the comment.
/// </summary>
internal sealed class FormDirectiveMarker : FormDirective
{
    [Inject]
    private IOptions<FormEndpointOptions> Options { get; set; } = default!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (Options.Value.Forms.ContainsKey(Model.Name))
        {
            builder.AddMarkupContent(0, FormMarker.Of(Model.Name));
        }
    }
}
