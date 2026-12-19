namespace NetEvolve.ForgeCMS.Tests.Integration.Authors;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A host component for the author page: name, bio, links and the post list slot.</summary>
public sealed class TestAuthorPage : AuthorPage
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "section");
        builder.OpenElement(1, "h1");
        builder.AddContent(2, Model.Author.Name);
        builder.CloseElement();
        builder.OpenElement(3, "p");
        builder.AddAttribute(4, "class", "bio");
        builder.AddContent(5, Model.Author.Bio);
        builder.CloseElement();
        builder.OpenElement(6, "p");
        builder.AddAttribute(7, "class", "url");
        builder.AddContent(8, Model.Author.Url.OriginalString);
        builder.CloseElement();
        builder.OpenComponent<ForgeTemplate>(9);
        builder.AddAttribute(10, nameof(ForgeTemplate.Slot), typeof(PostList));
        builder.AddAttribute(11, nameof(ForgeTemplate.Model), Model.Posts);
        builder.CloseComponent();
        builder.CloseElement();
    }
}
