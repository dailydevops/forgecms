namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

using System.Text;

/// <summary>Synthetic, minimal files with a valid signature of each allowed type.</summary>
internal static class UploadSamples
{
    internal static readonly UploadSample Png = new(
        "png",
        "png",
        "image/png",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0],
        8
    );

    internal static readonly UploadSample Jpeg = new(
        "jpeg",
        "jpg",
        "image/jpeg",
        [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46],
        3
    );

    internal static readonly UploadSample Gif87 = new(
        "gif87",
        "gif",
        "image/gif",
        Encoding.ASCII.GetBytes("GIF87a\x01\0\x01\0"),
        6
    );

    internal static readonly UploadSample Gif89 = new(
        "gif89",
        "gif",
        "image/gif",
        Encoding.ASCII.GetBytes("GIF89a\x01\0\x01\0"),
        6
    );

    internal static readonly UploadSample WebP = new(
        "webp",
        "webp",
        "image/webp",
        [.. "RIFF"u8, 0x1A, 0, 0, 0, .. "WEBPVP8 "u8],
        12
    );

    // ISO BMFF: box size 24, "ftyp", major brand "avif", minor version 0, compatible brands "avif" "mif1".
    internal static readonly UploadSample Avif = new(
        "avif",
        "avif",
        "image/avif",
        [0, 0, 0, 24, .. "ftypavif"u8, 0, 0, 0, 0, .. "avifmif1"u8],
        24
    );

    internal static readonly UploadSample Pdf = new(
        "pdf",
        "pdf",
        "application/pdf",
        Encoding.ASCII.GetBytes("%PDF-1.7\n"),
        5
    );

    internal static readonly UploadSample[] All = [Png, Jpeg, Gif87, Gif89, WebP, Avif, Pdf];

    /// <summary>The first of each type: one sample per expected type.</summary>
    internal static readonly UploadSample[] OnePerType = [Png, Jpeg, Gif89, WebP, Avif, Pdf];

    internal static UploadSample Get(string name) => All.Single(s => s.Name == name);

    internal static byte[] Padded(UploadSample sample, int totalLength)
    {
        var bytes = new byte[totalLength];
        sample.Bytes.CopyTo(bytes, 0);
        return bytes;
    }
}
