namespace NetEvolve.ForgeCMS.Tests.Unit.Rendering;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class AsyncComponent : ComponentBase
{
    private bool _done;

    [Parameter]
    public ForgeModel? Model { get; set; }

    protected override async Task OnInitializedAsync()
    {
        await Task.Delay(5);
        _done = true;
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (_done)
        {
            builder.AddContent(0, "done");
        }
    }
}
