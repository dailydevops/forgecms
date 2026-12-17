namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="PostList"/>.</summary>
public sealed class TestPostList : PostList
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "section");
        builder.AddAttribute(1, "class", "list");
        builder.OpenElement(2, "h1");
        builder.AddContent(3, Model.Title);
        builder.CloseElement();
        if (Model.Intro is { } intro)
        {
            builder.OpenElement(4, "div");
            builder.AddAttribute(5, "class", "intro");
            builder.AddContent(6, intro);
            builder.CloseElement();
        }

        foreach (var post in Model.Posts)
        {
            builder.OpenComponent<ForgeTemplate>(7);
            builder.AddAttribute(8, nameof(ForgeTemplate.Slot), typeof(PostCard));
            builder.AddAttribute(9, nameof(ForgeTemplate.Model), post);
            builder.CloseComponent();
        }

        builder.OpenElement(10, "p");
        builder.AddAttribute(11, "class", "page-info");
        builder.AddContent(12, $"Page {Model.Page} of {Model.PageCount}");
        builder.CloseElement();
        if (Model.PreviousPageUrl is { } previous)
        {
            builder.OpenElement(13, "a");
            builder.AddAttribute(14, "rel", "prev");
            builder.AddAttribute(15, "href", previous.OriginalString);
            builder.AddContent(16, "Previous");
            builder.CloseElement();
        }

        if (Model.NextPageUrl is { } next)
        {
            builder.OpenElement(17, "a");
            builder.AddAttribute(18, "rel", "next");
            builder.AddAttribute(19, "href", next.OriginalString);
            builder.AddContent(20, "Next");
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
