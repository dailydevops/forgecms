namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>The result of <see cref="LinkProbe"/>: the kind, the status code (0 when there is none) and the reason for <see cref="ProbeKind.Blocked"/>. <c>NotChecked</c>: the budget refused a request to the link's own address, so the link was not checked.</summary>
internal readonly record struct ProbeResult(
    ProbeKind Kind,
    int Status = 0,
    BlockReason Reason = BlockReason.Invalid,
    bool NotChecked = false
);
