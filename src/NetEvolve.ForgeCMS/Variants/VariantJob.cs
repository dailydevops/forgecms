namespace NetEvolve.ForgeCMS.Variants;

using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Work for the variant worker: one original, or <see langword="null"/> for every image.</summary>
internal readonly record struct VariantJob(AssetPath? Original);
