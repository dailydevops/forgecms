namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TestRelatedPosts : RelatedPosts
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "ul");
        builder.AddAttribute(1, "class", "related");
        foreach (var post in Model.Posts)
        {
            builder.OpenElement(2, "li");
            builder.OpenElement(3, "a");
            builder.AddAttribute(4, "href", post.Url.OriginalString);
            builder.AddContent(5, post.Title);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
