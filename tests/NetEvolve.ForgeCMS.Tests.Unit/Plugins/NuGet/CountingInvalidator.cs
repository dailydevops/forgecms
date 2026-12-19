namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.NuGet;

using NetEvolve.ForgeCMS.Abstractions.Caching;

internal sealed class CountingInvalidator : ISiteCacheInvalidator
{
    internal int Calls { get; private set; }

    public Task InvalidateAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return Task.CompletedTask;
    }
}
