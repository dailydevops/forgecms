namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TestSeriesNavigation : SeriesNavigation
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "ol");
        builder.AddAttribute(1, "class", "series");
        builder.AddAttribute(2, "data-name", Model.Name);
        foreach (var entry in Model.Entries)
        {
            builder.OpenElement(3, "li");
            builder.AddAttribute(4, "class", entry.IsCurrent ? "current" : "other");
            builder.OpenElement(5, "a");
            builder.AddAttribute(6, "href", entry.Url.OriginalString);
            builder.AddContent(7, entry.Title);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
