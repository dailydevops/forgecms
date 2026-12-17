namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="PostCard"/>.</summary>
public sealed class TestPostCard : PostCard
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "article");
        builder.AddAttribute(1, "class", "card");
        builder.OpenElement(2, "a");
        builder.AddAttribute(3, "href", Model.Url.OriginalString);
        builder.AddContent(4, Model.Title);
        builder.CloseElement();
        if (Model.Date is { } date)
        {
            builder.OpenElement(5, "time");
            builder.AddContent(6, date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            builder.CloseElement();
        }

        builder.OpenElement(7, "p");
        builder.AddContent(8, Model.Summary);
        builder.CloseElement();
        builder.CloseElement();
    }
}
