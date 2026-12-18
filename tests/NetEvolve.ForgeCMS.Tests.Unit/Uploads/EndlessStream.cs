namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

/// <summary>A stream of valid PNG start bytes followed by zeros, without an end; counts what is read.</summary>
internal sealed class EndlessStream(bool seekable) : Stream
{
    public long BytesRead { get; private set; }

    public override bool CanRead => true;

    public override bool CanSeek => seekable;

    public override bool CanWrite => false;

    public override long Length => seekable ? long.MaxValue / 2 : throw new NotSupportedException();

    public override long Position
    {
        get => seekable ? 0 : throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        buffer.Clear();
        UploadSamples.Png.Bytes.AsSpan(0, Math.Min(buffer.Length, 8)).CopyTo(buffer);
        BytesRead += buffer.Length;
        return buffer.Length;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Read(buffer.Span));

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
