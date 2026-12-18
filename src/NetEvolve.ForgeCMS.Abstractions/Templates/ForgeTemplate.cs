namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

/// <summary>Renders the component registered for a slot, also from inside a theme component to render nested slots: <c>&lt;ForgeTemplate Slot="typeof(PostCard)" Model="..." /&gt;</c>.</summary>
public sealed class ForgeTemplate : ComponentBase
{
    /// <summary>Gets or sets the slot type to render.</summary>
    [Parameter, EditorRequired]
    public required Type Slot { get; set; }

    /// <summary>Gets or sets the model passed to the resolved component.</summary>
    [Parameter, EditorRequired]
    public required ForgeModel Model { get; set; }

    [Inject]
    private IForgeTemplateResolver Resolver { get; set; } = default!;

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var component = Resolver.Resolve(Slot);
        if (component is null)
        {
            if (Slot.IsDefined(typeof(OptionalSlotAttribute), inherit: false))
            {
                return;
            }

            throw new InvalidOperationException($"No component is registered for slot '{Slot.Name}'.");
        }

        builder.OpenComponent<DynamicComponent>(0);
        builder.AddAttribute(1, nameof(DynamicComponent.Type), component);
        builder.AddAttribute(
            2,
            nameof(DynamicComponent.Parameters),
            new Dictionary<string, object?> { [nameof(Model)] = Model }
        );
        builder.CloseComponent();
    }
}
