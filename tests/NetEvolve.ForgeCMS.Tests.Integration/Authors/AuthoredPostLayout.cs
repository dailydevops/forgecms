namespace NetEvolve.ForgeCMS.Tests.Integration.Authors;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>A post layout that renders the author box of the model, to test what the core puts there.</summary>
public sealed class AuthoredPostLayout : PostLayout
{
    [Inject]
    private RenderCounter Counter { get; set; } = default!;

    protected override void OnInitialized() => Counter.Count();

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "article");
        builder.OpenElement(1, "h1");
        builder.AddContent(2, Model.Title);
        builder.CloseElement();
        builder.OpenComponent<ForgeTemplate>(3);
        builder.AddAttribute(4, nameof(ForgeTemplate.Slot), typeof(AuthorBox));
        builder.AddAttribute(5, nameof(ForgeTemplate.Model), new AuthorBoxModel(Model.Authors));
        builder.CloseComponent();
        builder.CloseElement();
    }
}
