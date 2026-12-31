namespace NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>An image format the processor reads and writes.</summary>
public enum ImageFormat
{
    /// <summary>JPEG (<c>image/jpeg</c>). Has no alpha channel; transparency is flattened onto white.</summary>
    Jpeg,

    /// <summary>PNG (<c>image/png</c>), lossless.</summary>
    Png,

    /// <summary>WebP (<c>image/webp</c>).</summary>
    WebP,

    /// <summary>AVIF (<c>image/avif</c>). Encoding is slow and memory hungry: callers should run it in the background.</summary>
    Avif,
}
