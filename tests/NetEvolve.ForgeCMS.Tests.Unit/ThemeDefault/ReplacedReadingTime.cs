namespace NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class ReplacedReadingTime : ReadingTime
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "class", "replaced-reading-time");
        builder.AddContent(2, Model.Minutes);
        builder.CloseElement();
    }
}
