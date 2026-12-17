namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="NotFound"/>.</summary>
public sealed class TestNotFound : NotFound
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "h1");
        builder.AddContent(1, "Not found");
        builder.CloseElement();
        builder.OpenElement(2, "p");
        builder.AddAttribute(3, "class", "path");
        builder.AddContent(4, Model.RequestedPath);
        builder.CloseElement();
    }
}
