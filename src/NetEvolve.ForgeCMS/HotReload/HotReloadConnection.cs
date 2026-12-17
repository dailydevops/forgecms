namespace NetEvolve.ForgeCMS.HotReload;

using System.Threading.Channels;

/// <summary>One reload client: a channel of capacity one, because a pending reload already covers every later change.</summary>
internal sealed class HotReloadConnection : IDisposable
{
    private readonly HotReloadHub _hub;
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true }
    );

    internal HotReloadConnection(HotReloadHub hub) => _hub = hub;

    internal ChannelReader<bool> Reader => _channel.Reader;

    internal void Notify() => _ = _channel.Writer.TryWrite(true);

    internal void Complete() => _ = _channel.Writer.TryComplete();

    public void Dispose()
    {
        _hub.Leave(this);
        Complete();
    }
}
