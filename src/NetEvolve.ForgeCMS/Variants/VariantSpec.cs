namespace NetEvolve.ForgeCMS.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>One derived asset that has to exist for an original.</summary>
internal readonly record struct VariantSpec(Placement Placement, int Width, ImageFormat Format, AssetPath Path);
