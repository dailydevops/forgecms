namespace NetEvolve.ForgeCMS.Tests.Unit.Publishing;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>An <see cref="IContentRouteIndex"/> that answers only <c>ReEvaluateAsync</c>, with a delegate; every other member throws.</summary>
public class ScriptedIndex : DispatchProxy
{
    private Func<DateTimeOffset, ReEvaluation> _script = _ => new ReEvaluation([], null);

    internal static IContentRouteIndex Create(Func<DateTimeOffset, ReEvaluation> script)
    {
        var proxy = Create<IContentRouteIndex, ScriptedIndex>();
        ((ScriptedIndex)(object)proxy)._script = script;
        return proxy;
    }

    /// <inheritdoc/>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (targetMethod?.Name == nameof(IContentRouteIndex.RefreshAsync))
        {
            return ValueTask.CompletedTask;
        }

        if (targetMethod?.Name != nameof(IContentRouteIndex.ReEvaluateAsync))
        {
            throw new NotSupportedException(targetMethod?.Name);
        }

        return new ValueTask<ReEvaluation>(_script((DateTimeOffset)args[0]!));
    }
}
