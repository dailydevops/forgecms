namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="NoteDirective"/>.</summary>
public sealed class TestNoteDirective : NoteDirective
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "aside");
        builder.AddAttribute(1, "class", "note");
        builder.AddAttribute(2, "data-kind", Model.Kind);
        builder.AddContent(3, Model.Content);
        builder.CloseElement();
    }
}
