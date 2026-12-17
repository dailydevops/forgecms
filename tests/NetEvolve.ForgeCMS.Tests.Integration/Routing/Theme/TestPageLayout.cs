namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="PageLayout"/>.</summary>
public sealed class TestPageLayout : PageLayout
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "article");
        builder.AddAttribute(1, "class", "page");
        builder.OpenElement(2, "h1");
        builder.AddContent(3, Model.Title);
        builder.CloseElement();
        builder.OpenElement(4, "div");
        builder.AddContent(5, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
    }
}
