namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class TermProbeSiteLayout : SiteLayout
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "html");
        builder.OpenElement(1, "body");
        builder.OpenElement(2, "pre");
        builder.AddAttribute(3, "id", "term");
        builder.AddContent(4, Model.Head.Term?.ToString() ?? "none");
        builder.CloseElement();
        builder.OpenElement(5, "main");
        builder.AddContent(6, Model.Content);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    }
}
