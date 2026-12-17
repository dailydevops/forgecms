namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>An asset's metadata together with a factory that opens its content.</summary>
/// <param name="Info">The asset metadata.</param>
/// <param name="OpenReadAsync">Opens a new readable stream over the content; the caller disposes it.</param>
public sealed record AssetHandle(AssetInfo Info, Func<CancellationToken, ValueTask<Stream>> OpenReadAsync);
