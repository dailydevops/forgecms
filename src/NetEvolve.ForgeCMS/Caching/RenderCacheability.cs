namespace NetEvolve.ForgeCMS.Caching;

using System.Runtime.CompilerServices;

/// <summary>
/// Lets a rendering say that its result is only temporary (for example a diagram service that does not answer), so that no
/// cache level keeps it. A Markdown configurator says so by setting the document data <see cref="DocumentKey"/> to
/// <see langword="true"/>.
/// </summary>
internal static class RenderCacheability
{
    internal const string DocumentKey = "NetEvolve.ForgeCMS.DoNotCache";

    // The key of the temporary result on the exception that carries it past the cache.
    private const string ValueKey = "NetEvolve.ForgeCMS.TemporaryResult";

    private static readonly AsyncLocal<StrongBox<bool>?> Current = new();

    // Marks the render that is being tracked on this flow, if any.
    internal static void Forbid()
    {
        if (Current.Value is { } flag)
        {
            flag.Value = true;
        }
    }

    // Runs a render and reports whether it forbade caching; the answer is passed on to an enclosing tracked render.
    internal static async ValueTask<(T Value, bool Forbidden)> TrackAsync<T>(Func<ValueTask<T>> render)
    {
        // An async method restores AsyncLocal values for its caller when it returns.
        var outer = Current.Value;
        var flag = new StrongBox<bool>();
        Current.Value = flag;
        var value = await render().ConfigureAwait(false);
        if (flag.Value && outer is not null)
        {
            outer.Value = true;
        }

        return (value, flag.Value);
    }

    // Thrown out of a cache factory, so that the value reaches every caller that waited for it without being stored.
    internal static InvalidOperationException Uncacheable(object value) =>
        new("The result is temporary and is not cached.") { Data = { [ValueKey] = value } };

    internal static object? UncacheableValue(Exception exception) => exception.Data[ValueKey];
}
