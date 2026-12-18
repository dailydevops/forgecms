namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Renders the head contributions of the plugins. A theme places <c>&lt;HeadContributions Model="Model.Head" /&gt;</c> inside its <c>&lt;head&gt;</c>;
/// without it, no plugin can add to the head.
/// </summary>
public sealed class HeadContributions : ComponentBase
{
    private string _markup = string.Empty;

    /// <summary>Gets or sets the model passed to every contribution.</summary>
    [Parameter, EditorRequired]
    public required HeadModel Model { get; set; }

    [Inject]
    private IHeadContributionRenderer Renderer { get; set; } = default!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync() =>
        _markup = await Renderer.RenderAsync(Model, CancellationToken.None).ConfigureAwait(false);

    /// <inheritdoc />
    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (_markup.Length > 0)
        {
            builder.AddMarkupContent(0, _markup);
        }
    }
}
