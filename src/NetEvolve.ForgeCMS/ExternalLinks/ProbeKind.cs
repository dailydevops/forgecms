namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>What the probe found out about one link.</summary>
internal enum ProbeKind
{
    /// <summary>Reachable.</summary>
    Ok,

    /// <summary>The server answered <c>404</c> or <c>410</c>.</summary>
    Broken,

    /// <summary>Network error, time-out, TLS failure, <c>5xx</c>, too many redirects, a loop or a downgrade.</summary>
    Failed,

    /// <summary>No verdict: throttled, skipped, another <c>4xx</c> or an answer that says nothing. Not reported.</summary>
    Inconclusive,

    /// <summary>The rules never request this link or one of its redirect targets.</summary>
    Blocked,
}
