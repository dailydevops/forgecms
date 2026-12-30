namespace NetEvolve.ForgeCMS.Tests.Integration.DynamicSlots;

/// <summary>Hands out a new number on every call, to show that a slot is rendered again for each request.</summary>
public sealed class DynamicStamp
{
    private int _next;

    /// <summary>Gets the next number, starting at 1.</summary>
    public int Next() => Interlocked.Increment(ref _next);
}
