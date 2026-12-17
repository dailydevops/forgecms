namespace NetEvolve.ForgeCMS.Tests.Integration.Http;

using System.IO.Compression;
using Microsoft.AspNetCore.Http;

/// <summary>A raw test response.</summary>
internal sealed record HttpResult(int Status, IHeaderDictionary Headers, byte[] Body)
{
    internal string Header(string name) => Headers.TryGetValue(name, out var value) ? value.ToString() : string.Empty;

    /// <summary>Gets the body as text, decoded according to <c>Content-Encoding</c>.</summary>
    internal string Text()
    {
        using var input = new MemoryStream(Body);
        Stream stream = Header("Content-Encoding") switch
        {
            "br" => new BrotliStream(input, CompressionMode.Decompress),
            "gzip" => new GZipStream(input, CompressionMode.Decompress),
            _ => input,
        };
        using (stream)
        using (var reader = new StreamReader(stream))
        {
            return reader.ReadToEnd();
        }
    }
}
