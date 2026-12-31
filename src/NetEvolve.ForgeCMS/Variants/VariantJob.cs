namespace NetEvolve.ForgeCMS.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>
/// Work for the variant worker: one original, or <see langword="null"/> for every image; <paramref name="Placement"/> limits the
/// work on one original to the variants of that placement.
/// </summary>
internal readonly record struct VariantJob(AssetPath? Original, string? Placement = null);
