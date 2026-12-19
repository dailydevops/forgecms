namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class ReplacementReadingTime : ReadingTime
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "class", "replaced-reading-time");
        builder.AddContent(2, $"about {Model.Minutes}");
        builder.CloseElement();
    }
}
