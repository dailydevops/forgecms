namespace NetEvolve.ForgeCMS.Caching;

using System.Buffers;
using System.ComponentModel;
using Microsoft.Extensions.Caching.Hybrid;

/// <summary>
/// The value of the page cache. Sealed and immutable, so <see cref="HybridCache"/> hands the same instance to every hit
/// instead of a copy of the bytes, which consumers can only read.
/// </summary>
[ImmutableObject(true)]
internal sealed class CachedPage(byte[] bytes)
{
    internal ReadOnlyMemory<byte> Bytes { get; } = bytes;

    // The second level holds the raw bytes, without an envelope.
    internal sealed class Serializer : IHybridCacheSerializer<CachedPage>
    {
        public CachedPage Deserialize(ReadOnlySequence<byte> source) => new(source.ToArray());

        public void Serialize(CachedPage value, IBufferWriter<byte> target) => target.Write(value.Bytes.Span);
    }
}
