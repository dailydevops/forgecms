namespace NetEvolve.ForgeCMS.Assets.Processing.NetVips;

using NetEvolve.ForgeCMS.Abstractions.Processing;

/// <summary>Options of the NetVips asset processor.</summary>
public sealed class AssetProcessingOptions
{
    /// <summary>Gets or sets the input limits. The default is <see cref="AssetProcessingLimits.Default"/>.</summary>
    public AssetProcessingLimits Limits { get; set; } = AssetProcessingLimits.Default;

    /// <summary>Gets or sets the AVIF encoder effort from 0 (fastest, largest file) to 9 (slowest). The default is 4.</summary>
    public int AvifEffort { get; set; } = 4;

    /// <summary>
    /// Gets or sets the number of threads libvips uses per operation, or <see langword="null"/> for its default (the number of CPU
    /// cores). Note that libvips has one process-wide setting: it applies to everything that uses libvips in the process.
    /// </summary>
    public int? Threads { get; set; }

    /// <summary>Gets or sets how many AVIF encodes run at the same time; the others wait. The default is 1, as an encode needs a lot of memory.</summary>
    public int MaxConcurrentAvifEncodes { get; set; } = 1;

    internal AssetProcessingOptions Validated()
    {
        if (Limits is not { MaxInputBytes: > 0, MaxWidth: > 0, MaxHeight: > 0 })
        {
            throw new ArgumentException("Limits must be set and all of its values positive.", nameof(Limits));
        }

        if (AvifEffort is < 0 or > 9)
        {
            throw new ArgumentException("AvifEffort must be between 0 and 9.", nameof(AvifEffort));
        }

        if (Threads is < 1)
        {
            throw new ArgumentException("Threads must be at least 1.", nameof(Threads));
        }

        if (MaxConcurrentAvifEncodes < 1)
        {
            throw new ArgumentException(
                "MaxConcurrentAvifEncodes must be at least 1.",
                nameof(MaxConcurrentAvifEncodes)
            );
        }

        return this;
    }
}
