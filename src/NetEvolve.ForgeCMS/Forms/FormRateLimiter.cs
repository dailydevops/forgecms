namespace NetEvolve.ForgeCMS.Forms;

using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

/// <summary>A fixed window per client address. Behind a proxy the host must enable forwarded headers, or every visitor shares one address.</summary>
internal sealed class FormRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> _limiter;
    private readonly TimeSpan _window;

    public FormRateLimiter(IOptions<FormEndpointOptions> options)
    {
        var o = options.Value;
        _window = o.Window;
        _limiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = o.PermitLimit,
                    Window = o.Window,
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
        );
    }

    /// <summary>Takes one permit; when none is left, <paramref name="retryAfter"/> says how long to wait.</summary>
    internal bool TryAcquire(HttpContext context, out TimeSpan retryAfter)
    {
        using var lease = _limiter.AttemptAcquire(context);
        retryAfter = lease.IsAcquired || !lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? _window : wait;
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
