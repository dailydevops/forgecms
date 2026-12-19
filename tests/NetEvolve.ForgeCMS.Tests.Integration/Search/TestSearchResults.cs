namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>Test theme component for <see cref="SearchResults"/>; counts its renders.</summary>
public sealed class TestSearchResults : SearchResults
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "section");
        builder.AddAttribute(1, "class", "results");
        builder.AddAttribute(2, "data-error", Model.Error?.ToString() ?? "none");
        builder.AddAttribute(3, "data-state", Model.State.ToString());
        builder.AddAttribute(4, "data-total", Model.TotalCount);
        builder.AddAttribute(5, "data-page", Model.Page);
        builder.AddAttribute(6, "data-pages", Model.PageCount);
        builder.OpenElement(7, "p");
        builder.AddAttribute(8, "class", "q");
        builder.AddContent(9, Model.Query);
        builder.CloseElement();
        builder.OpenElement(10, "ol");
        foreach (var item in Model.Results)
        {
            builder.OpenElement(11, "li");
            builder.AddAttribute(25, "class", "hit");
            builder.OpenElement(12, "a");
            builder.AddAttribute(13, "href", item.Url.OriginalString);
            builder.AddContent(14, item.Title);
            builder.CloseElement();
            foreach (var part in item.Snippet)
            {
                builder.OpenElement(15, part.IsMatch ? "mark" : "span");
                builder.AddContent(16, part.Text);
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        if (Model.PreviousPageUrl is { } previous)
        {
            builder.OpenElement(17, "a");
            builder.AddAttribute(18, "class", "prev");
            builder.AddAttribute(19, "href", previous.OriginalString);
            builder.AddContent(20, "previous");
            builder.CloseElement();
        }

        if (Model.NextPageUrl is { } next)
        {
            builder.OpenElement(21, "a");
            builder.AddAttribute(22, "class", "next");
            builder.AddAttribute(23, "href", next.OriginalString);
            builder.AddContent(24, "next");
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
