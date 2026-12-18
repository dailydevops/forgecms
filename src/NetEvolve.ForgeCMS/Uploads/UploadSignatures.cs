namespace NetEvolve.ForgeCMS.Uploads;

using System.Buffers.Binary;

/// <summary>
/// The small signature table of the upload check: the file extension selects the expected type and the leading bytes must
/// match the signature of exactly that type. Nothing beyond the signature is parsed.
/// </summary>
internal static class UploadSignatures
{
    // The ftyp box of an AVIF file lists a handful of brands; anything larger is not parsed.
    private const int MaxAvifBoxSize = 256;

    private const int MinAvifBoxSize = 16;

    /// <summary>Maps the extension of the last path segment (case-insensitive) to the expected type.</summary>
    internal static bool TryGetExpected(string path, out UploadKind kind)
    {
        var name = path.AsSpan(path.AsSpan().LastIndexOf('/') + 1);
        var dot = name.LastIndexOf('.');
        var extension = dot < 0 ? default : name[(dot + 1)..];
        if (extension.Equals("png", StringComparison.OrdinalIgnoreCase))
        {
            kind = UploadKind.Png;
        }
        else if (
            extension.Equals("jpg", StringComparison.OrdinalIgnoreCase)
            || extension.Equals("jpeg", StringComparison.OrdinalIgnoreCase)
        )
        {
            kind = UploadKind.Jpeg;
        }
        else if (extension.Equals("gif", StringComparison.OrdinalIgnoreCase))
        {
            kind = UploadKind.Gif;
        }
        else if (extension.Equals("webp", StringComparison.OrdinalIgnoreCase))
        {
            kind = UploadKind.WebP;
        }
        else if (extension.Equals("avif", StringComparison.OrdinalIgnoreCase))
        {
            kind = UploadKind.Avif;
        }
        else if (extension.Equals("pdf", StringComparison.OrdinalIgnoreCase))
        {
            kind = UploadKind.Pdf;
        }
        else
        {
            kind = default;
            return false;
        }

        return true;
    }

    /// <summary>The media type derived from a verified signature.</summary>
    internal static string ContentTypeOf(UploadKind kind) =>
        kind switch
        {
            UploadKind.Png => "image/png",
            UploadKind.Jpeg => "image/jpeg",
            UploadKind.Gif => "image/gif",
            UploadKind.WebP => "image/webp",
            UploadKind.Avif => "image/avif",
            _ => "application/pdf",
        };

    internal static bool Matches(UploadKind kind, ReadOnlySpan<byte> data) =>
        kind switch
        {
            UploadKind.Png => data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
            UploadKind.Jpeg => data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
            UploadKind.Gif => data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8),
            UploadKind.WebP => data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8),
            UploadKind.Avif => MatchesAvif(data),
            _ => data.StartsWith("%PDF-"u8),
        };

    // ISO BMFF: the first box is "ftyp"; its size is bounded and must be fully present; the major brand or one of the
    // compatible brands inside that box must be "avif" or "avis".
    private static bool MatchesAvif(ReadOnlySpan<byte> data)
    {
        if (data.Length < MinAvifBoxSize || !data[4..8].SequenceEqual("ftyp"u8))
        {
            return false;
        }

        var size = BinaryPrimitives.ReadUInt32BigEndian(data);
        if (size is < MinAvifBoxSize or > MaxAvifBoxSize || size % 4 != 0 || size > data.Length)
        {
            return false;
        }

        if (IsAvifBrand(data[8..12]))
        {
            return true;
        }

        for (var offset = 16; offset < size; offset += 4)
        {
            if (IsAvifBrand(data.Slice(offset, 4)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAvifBrand(ReadOnlySpan<byte> brand) =>
        brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8);
}
