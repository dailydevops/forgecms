namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>The result of <see cref="LinkProbe"/>: the kind, the status code (0 when there is none) and the reason for <see cref="ProbeKind.Blocked"/>.</summary>
internal readonly record struct ProbeResult(ProbeKind Kind, int Status = 0, BlockReason Reason = BlockReason.Invalid);
