namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class ProbeAuthorOverview : AuthorOverview
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var first = Model.Authors[0];
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "id", "probe");
        builder.AddContent(
            2,
            $"{Model.Title}|{Model.Authors.Count}|{first.Name}|{first.Url.OriginalString}|{first.Count}"
        );
        builder.CloseElement();
    }
}
