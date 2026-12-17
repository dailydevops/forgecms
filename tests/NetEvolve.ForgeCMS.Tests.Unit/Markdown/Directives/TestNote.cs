namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TestNote : NoteDirective
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "aside");
        builder.AddAttribute(1, "class", "note-" + Model.Kind);
        builder.AddContent(2, Model.Content);
        builder.CloseElement();
    }
}
