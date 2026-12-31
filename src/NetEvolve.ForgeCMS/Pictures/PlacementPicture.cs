namespace NetEvolve.ForgeCMS.Pictures;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Variants;

/// <summary>
/// Renders an asset for a placement as a <c>&lt;picture&gt;</c> with AVIF and WebP sources built from the variants that exist
/// (<see cref="IVariantCatalog"/>). Without a variant, or for an unknown placement (one warning is logged), the original is
/// rendered as a plain <c>&lt;img&gt;</c>. The component never throws into the page for missing variants or placements.
/// </summary>
public sealed partial class PlacementPicture : ComponentBase
{
    /// <summary>Gets or sets the path of the original asset.</summary>
    [Parameter, EditorRequired]
    public AssetPath AssetPath { get; set; }

    /// <summary>Gets or sets the name of the placement.</summary>
    [Parameter, EditorRequired]
    public string Placement { get; set; } = string.Empty;

    /// <summary>Gets or sets the alternative text. Required; an empty string marks a decorative image.</summary>
    [Parameter, EditorRequired]
    public string Alt { get; set; } = string.Empty;

    /// <summary>Gets or sets the <c>sizes</c> attribute; defaults to <c>100vw</c>.</summary>
    [Parameter]
    public string? Sizes { get; set; }

    /// <summary>Gets or sets a value indicating whether the image loads eagerly (above the fold) instead of lazily.</summary>
    [Parameter]
    public bool Eager { get; set; }

    /// <summary>Gets or sets an optional CSS class for the <c>&lt;img&gt;</c>.</summary>
    [Parameter]
    public string? Class { get; set; }

    [Inject]
    private IPlacementCatalog Placements { get; set; } = null!;

    [Inject]
    private IVariantCatalog Variants { get; set; } = null!;

    [Inject]
    private ILogger<PlacementPicture> Logger { get; set; } = null!;

    private string _html = string.Empty;

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        var known = Placements.TryGet(Placement, out var placement);
        if (!known)
        {
            LogUnknownPlacement(Logger, Placement, AssetPath.Value);
        }

        var variants = known ? await Variants.ListAsync(AssetPath).ConfigureAwait(false) : [];
        _html = PictureMarkup.Build(
            AssetPath,
            placement,
            variants,
            Alt,
            string.IsNullOrWhiteSpace(Sizes) ? PictureMarkup.DefaultSizes : Sizes,
            Eager,
            Class
        );
    }

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddMarkupContent(0, _html);
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Placement '{Placement}' is unknown; the original '{Asset}' is rendered as a plain image."
    )]
    private static partial void LogUnknownPlacement(ILogger logger, string placement, string asset);
}
