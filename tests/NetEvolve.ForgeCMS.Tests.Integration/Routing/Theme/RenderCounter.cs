namespace NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>Counts how often the test theme rendered a page or list body, to prove a request was served from the cache.</summary>
public sealed class RenderCounter
{
    private int _count;

    /// <summary>Gets the number of renders so far.</summary>
    public int Renders => Volatile.Read(ref _count);

    /// <summary>Records one render.</summary>
    public void Count() => _ = Interlocked.Increment(ref _count);
}
