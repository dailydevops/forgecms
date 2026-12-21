namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>An <see cref="IContentRouteIndex"/> that answers the item address and the overview address with fixed values.</summary>
public class StubRouteIndex : DispatchProxy
{
    private string? _address;
    private string? _overview;

    internal static IContentRouteIndex Create(string? address, string? overview)
    {
        var proxy = Create<IContentRouteIndex, StubRouteIndex>();
        var stub = (StubRouteIndex)(object)proxy;
        stub._address = address;
        stub._overview = overview;
        return proxy;
    }

    /// <inheritdoc/>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.Name switch
        {
            nameof(IContentRouteIndex.GetAddressAsync) => new ValueTask<ContentAddress?>(
                _address is null ? null : new ContentAddress(_address, false)
            ),
            nameof(IContentRouteIndex.GetOverviewAddressAsync) => new ValueTask<string?>(_overview),
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
}
