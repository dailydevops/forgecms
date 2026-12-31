namespace NetEvolve.ForgeCMS.Variants;

using System.Threading.Channels;
using NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>The hand-over from the request path to the background worker; never blocks the producer.</summary>
internal sealed class VariantQueue
{
    private readonly Channel<VariantJob> _channel = Channel.CreateUnbounded<VariantJob>(
        new UnboundedChannelOptions { SingleReader = true }
    );

    internal ChannelReader<VariantJob> Reader => _channel.Reader;

    internal void Enqueue(VariantJob job) => _ = _channel.Writer.TryWrite(job);
}
