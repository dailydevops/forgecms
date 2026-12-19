namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A post layout that records its model and writes every aid through its slot, as a theme does.</summary>
public sealed class AidsPostLayout : PostLayout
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
        builder.AddContent(3, Aid(typeof(PageToc), Model.Aids.Toc));
        builder.AddContent(4, Aid(typeof(ReadingTime), Model.Aids.ReadingTime));
        builder.OpenElement(5, "div");
        builder.AddContent(6, Model.Content);
        builder.CloseElement();
        builder.AddContent(7, Aid(typeof(SeriesNavigation), Model.Aids.Series));
        builder.AddContent(8, Aid(typeof(PostNavigation), Model.Aids.Navigation));
        builder.AddContent(9, Aid(typeof(RelatedPosts), Model.Aids.RelatedPosts));
        builder.CloseElement();
    }

    private static RenderFragment Aid(Type slot, ForgeModel? model) =>
        builder =>
        {
            if (model is null)
            {
                return;
            }

            builder.OpenComponent<ForgeTemplate>(0);
            builder.AddAttribute(1, nameof(ForgeTemplate.Slot), slot);
            builder.AddAttribute(2, nameof(ForgeTemplate.Model), model);
            builder.CloseComponent();
        };
}
