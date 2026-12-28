namespace NetEvolve.ForgeCMS.Tests.Integration.Comments;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

/// <summary>A post layout that only records its model, so the test sees what the builder put into it.</summary>
public sealed class CommentsPostLayout : PostLayout
{
    [Inject]
    private ModelSink Sink { get; set; } = default!;

    protected override void OnInitialized() => Sink.Models[Model.Title] = Model;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, Model.Content);
    }
}
