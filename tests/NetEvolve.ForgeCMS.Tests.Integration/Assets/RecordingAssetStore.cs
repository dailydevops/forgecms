namespace NetEvolve.ForgeCMS.Tests.Integration.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;

/// <summary>Wraps the in-memory asset store, counts reads and can fail or hand out a tracked stream.</summary>
internal sealed class RecordingAssetStore : IAssetStore
{
    private readonly InMemoryAssetStore _inner = new();
    private int _gets;

    internal int Gets => Volatile.Read(ref _gets);

    internal Exception? Fault { get; set; }

    /// <summary>Gets the streams that were opened for reading.</summary>
    internal List<TrackedStream> Opened { get; } = [];

    internal async Task AddAsync(string path, string content, string contentType, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(content));
        _ = await _inner.SaveAsync(new AssetPath(path), stream, contentType, null, ct);
    }

    public async ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _gets);
        if (Fault is not null)
        {
            throw Fault;
        }

        var handle = await _inner.GetAsync(path, ct);
        return handle is null
            ? null
            : handle with
            {
                OpenReadAsync = async c =>
                {
                    var tracked = new TrackedStream(await handle.OpenReadAsync(c));
                    Opened.Add(tracked);
                    return tracked;
                },
            };
    }

    public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct) =>
        _inner.ListAsync(query, ct);

    public ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    ) => _inner.SaveAsync(path, content, contentType, expectedVersion, ct);

    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
        _inner.DeleteAsync(path, expectedVersion, ct);

    internal sealed class TrackedStream(Stream inner) : Stream
    {
        internal bool IsDisposed { get; private set; }

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
