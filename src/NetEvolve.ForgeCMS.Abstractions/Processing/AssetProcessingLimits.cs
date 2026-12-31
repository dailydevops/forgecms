namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>
/// The limits an <see cref="IAssetProcessor"/> enforces on the input before it allocates pixel memory (the output is never larger,
/// as nothing is enlarged). The size is checked before reading the whole stream, the dimensions from the header before decoding.
/// </summary>
public sealed record AssetProcessingLimits
{
    /// <summary>Gets the default limits: 25 MiB, 8192 by 8192 pixels.</summary>
    public static AssetProcessingLimits Default { get; } = new();

    /// <summary>Gets the largest accepted input in bytes. The default is 25 MiB.</summary>
    public long MaxInputBytes { get; init; } = 25L * 1024 * 1024;

    /// <summary>Gets the widest accepted input in pixels. The default is 8192.</summary>
    public int MaxWidth { get; init; } = 8192;

    /// <summary>Gets the highest accepted input in pixels. The default is 8192.</summary>
    public int MaxHeight { get; init; } = 8192;
}
