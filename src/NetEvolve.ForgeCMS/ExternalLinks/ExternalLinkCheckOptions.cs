namespace NetEvolve.ForgeCMS.ExternalLinks;

/// <summary>
/// Options of the external link check (<see cref="NetEvolve.ForgeCMS.ForgeCmsOptions.ExternalLinkCheck"/>): an optional background service
/// that requests the external <c>http</c> and <c>https</c> links of published content and reports broken ones as content
/// diagnostics. It is off by default; without <see cref="Enabled"/> no HTTP client is created, no host name is resolved
/// and no socket is opened. The options only tune the operation; there is no option that changes which addresses are
/// requested. A value outside its range is clamped with a warning when the host starts. The values are read once.
/// </summary>
public sealed class ExternalLinkCheckOptions
{
    /// <summary>Gets or sets a value indicating whether the check runs. The default is <see langword="false"/>.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the time between two runs. The default is 24 hours; the range is 1 hour to 7 days.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Gets or sets the time limit of one hop (the <c>HEAD</c> and the fallback <c>GET</c> to one address). The default is 10 seconds; the range is 1 to 60 seconds.</summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets or sets the number of links that are checked at the same time. The default is 4; the range is 1 to 16.</summary>
    public int MaxConcurrency { get; set; } = 4;

    /// <summary>Gets or sets the minimum time between two requests to the same host. The default is 1 second; the range is 0.25 to 60 seconds.</summary>
    public TimeSpan MinHostInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets or sets the number of distinct links that are checked per run, least recently checked first; cached links and links beyond the per-host request limit do not count. The default is 1000; the range is 1 to 10,000.</summary>
    public int MaxLinksPerRun { get; set; } = 1000;

    /// <summary>Gets or sets how long a working link is not requested again. The default is 24 hours; the range is 1 minute to 30 days.</summary>
    public TimeSpan SuccessCacheDuration { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Gets or sets how long a failed link is not requested again. The default is 1 hour; the range is 1 minute to 30 days.</summary>
    public TimeSpan FailureCacheDuration { get; set; } = TimeSpan.FromHours(1);
}
