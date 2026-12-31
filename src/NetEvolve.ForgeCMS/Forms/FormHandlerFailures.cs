namespace NetEvolve.ForgeCMS.Forms;

/// <summary>
/// Counts the failed handlers of one <c>FormSubmitted</c> publication. The event dispatcher swallows handler failures for every
/// event; for this one it reports them here, so that the form endpoint can tell the visitor without a change of the public contracts.
/// The tally flows with the asynchronous call of the endpoint, so concurrent submissions do not see each other's failures.
/// </summary>
internal static class FormHandlerFailures
{
    private static readonly AsyncLocal<Tally?> Current = new();

    internal static Tally Begin() => Current.Value = new Tally();

    internal static void End() => Current.Value = null;

    /// <summary>Counts one failed handler for the publication in progress, if there is one.</summary>
    internal static void Note()
    {
        if (Current.Value is { } tally)
        {
            _ = Interlocked.Increment(ref tally._count);
        }
    }

    internal sealed class Tally
    {
        internal int _count;

        internal int Count => Volatile.Read(ref _count);
    }
}
