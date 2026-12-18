namespace NetEvolve.ForgeCMS.Tests.Integration.Preview;

using Microsoft.AspNetCore.Http;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Preview;

/// <summary>Permits a request that carries the header <c>X-Test-Editor</c>; can also throw, to test failing closed.</summary>
internal sealed class TestPreviewAuthorizer : IPreviewAuthorizer
{
    internal const string Header = "X-Test-Editor";
    private int _calls;

    internal int Calls => Volatile.Read(ref _calls);

    internal bool Throws { get; set; }

    internal bool Denies { get; set; }

    public ValueTask<bool> MayPreviewAsync(HttpContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        return Throws
            ? throw new InvalidOperationException("The authorization backend is down.")
            : ValueTask.FromResult(!Denies && context.Request.Headers.ContainsKey(Header));
    }

    public ValueTask<bool> MayPreviewAsync(HttpContext context, ContentItem item, CancellationToken ct) =>
        MayPreviewAsync(context, ct);
}
