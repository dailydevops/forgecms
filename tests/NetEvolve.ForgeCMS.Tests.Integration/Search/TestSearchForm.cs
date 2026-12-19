namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>Test theme component for <see cref="SearchForm"/>.</summary>
public sealed class TestSearchForm : SearchForm
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "form");
        builder.AddAttribute(1, "class", "search-form");
        builder.AddAttribute(2, "action", Model.Action);
        builder.OpenElement(3, "input");
        builder.AddAttribute(4, "name", Model.ParameterName);
        builder.AddAttribute(5, "value", Model.Query);
        builder.CloseElement();
        builder.CloseElement();
    }
}
