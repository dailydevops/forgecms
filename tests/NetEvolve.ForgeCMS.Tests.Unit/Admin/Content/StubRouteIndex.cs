namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>An <see cref="IContentRouteIndex"/> that answers the item address and the overview address with fixed values.</summary>
public class StubRouteIndex : DispatchProxy
{
    private string? _address;
    private string? _overview;

    /// <summary>Gets or sets a delegate whose task <c>GetAddressAsync</c> waits for before it answers; <see langword="null"/> answers at once.</summary>
    internal Func<CancellationToken, Task>? Gate { get; set; }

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
                AddressAsync(args is [_, CancellationToken ct] ? ct : CancellationToken.None)
            ),
            nameof(IContentRouteIndex.GetOverviewAddressAsync) => new ValueTask<string?>(_overview),
            _ => throw new NotSupportedException(targetMethod?.Name),
        };

    private async Task<ContentAddress?> AddressAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Gate is not null)
        {
            await Gate(ct).ConfigureAwait(false);
        }

        return _address is null ? null : new ContentAddress(_address, false);
    }
}
