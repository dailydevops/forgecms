namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Test theme component for <see cref="PostLayout"/>.</summary>
public sealed class TestPostLayout : PostLayout
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "article");
        builder.AddAttribute(1, "class", "post");
        builder.OpenElement(2, "h1");
        builder.AddContent(3, Model.Title);
        builder.CloseElement();
        if (Model.Date is { } date)
        {
            builder.OpenElement(4, "time");
            builder.AddContent(5, date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            builder.CloseElement();
        }

        builder.OpenElement(6, "div");
        builder.AddContent(7, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
    }
}
