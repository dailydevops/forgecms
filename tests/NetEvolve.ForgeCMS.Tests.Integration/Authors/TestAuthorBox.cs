namespace NetEvolve.ForgeCMS.Tests.Integration.Authors;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A host component for the author box.</summary>
public sealed class TestAuthorBox : AuthorBox
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "ul");
        builder.AddAttribute(1, "class", "authors");
        foreach (var author in Model.Authors)
        {
            builder.OpenElement(2, "li");
            builder.OpenElement(3, "a");
            builder.AddAttribute(4, "href", author.Url.OriginalString);
            builder.AddContent(5, author.Name);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
