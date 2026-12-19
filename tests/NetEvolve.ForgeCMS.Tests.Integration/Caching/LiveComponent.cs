namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using Microsoft.AspNetCore.Components.Rendering;

public sealed class LiveComponent : LiveSlot
{
    [Microsoft.AspNetCore.Components.Inject]
    public LiveData Data { get; set; } = null!;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddContent(0, "live:" + Data.Value);
    }
}
