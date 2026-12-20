namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A page layout that records its model and writes the table of contents.</summary>
public sealed class AidsPageLayout : PageLayout
{
    [Inject]
    private ModelSink Sink { get; set; } = default!;

    protected override void OnInitialized() => Sink.Models[Model.Title] = Model;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "article");
        builder.OpenElement(1, "h1");
        builder.AddContent(2, Model.Title);
        builder.CloseElement();
        if (Model.Toc is { } toc)
        {
            builder.OpenComponent<ForgeTemplate>(3);
            builder.AddAttribute(4, nameof(ForgeTemplate.Slot), typeof(PageToc));
            builder.AddAttribute(5, nameof(ForgeTemplate.Model), toc);
            builder.CloseComponent();
        }

        builder.OpenElement(6, "div");
        builder.AddContent(7, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
    }
}
