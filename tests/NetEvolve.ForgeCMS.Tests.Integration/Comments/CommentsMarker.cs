namespace NetEvolve.ForgeCMS.Tests.Integration.Comments;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class CommentsMarker : NetEvolve.ForgeCMS.Abstractions.Templates.Comments
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "aside");
        builder.AddAttribute(1, "class", "test-comments");
        builder.AddContent(2, $"{Model.Title}|{Model.PageUrl}|{Model.Language}");
        builder.CloseElement();
    }
}
