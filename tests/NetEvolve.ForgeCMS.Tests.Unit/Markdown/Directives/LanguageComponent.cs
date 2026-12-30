namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.AspNetCore.Components.Rendering;

public sealed class LanguageComponent : LanguageSlot
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, $"<i>{Model.Title}|{Model.Language ?? "none"}</i>");
    }
}
