namespace NetEvolve.ForgeCMS.Tests.Integration.Feeds;

using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A host replacement of the feed slot.</summary>
public sealed class ReplacedFeed : FeedTemplate
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "replaced-feed");
        builder.AddAttribute(
            1,
            Model.Format.ToString(),
            Model.Entries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
        );
        builder.CloseElement();
    }
}
