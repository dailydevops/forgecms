namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Base class of every template, slot and directive. Themes and plugins derive from a slot type.</summary>
/// <typeparam name="TModel">The model the template renders.</typeparam>
public abstract class ForgeTemplate<TModel> : ComponentBase
    where TModel : ForgeModel
{
    /// <summary>Gets or sets the model to render.</summary>
    [Parameter, EditorRequired]
    public required TModel Model { get; set; }
}
