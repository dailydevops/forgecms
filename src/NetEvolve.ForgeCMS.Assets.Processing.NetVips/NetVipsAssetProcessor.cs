namespace NetEvolve.ForgeCMS.Assets.Processing.NetVips;

using global::NetVips;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using Vips = global::NetVips;

/// <summary>The <see cref="IAssetProcessor"/> on libvips. It decodes only after the byte and header checks passed.</summary>
internal sealed class NetVipsAssetProcessor : IAssetProcessor, IDisposable
{
    private const int NoBound = 10_000_000;
    private readonly AssetProcessingOptions _options;
    private readonly SemaphoreSlim _avifGate;

    internal NetVipsAssetProcessor(AssetProcessingOptions options)
    {
        _options = options;
        _avifGate = new SemaphoreSlim(options.MaxConcurrentAvifEncodes);
        if (options.Threads is { } threads)
        {
            Vips.NetVips.Concurrency = threads;
        }
    }

    public void Dispose() => _avifGate.Dispose();

    public ValueTask<ImageProcessingResult> CropAsync(
        Stream input,
        CropRequest request,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        return ProcessAsync(
            input,
            request.Output,
            (data, header) =>
                request.X < 0
                || request.Y < 0
                || request.Width < 1
                || request.Height < 1
                || (long)request.X + request.Width > header.Width
                || (long)request.Y + request.Height > header.Height
                    ? null
                    : Vips
                        .Image.NewFromBuffer(data, access: Enums.Access.Random, failOn: Enums.FailOn.Error)
                        .Autorot()
                        .Crop(request.X, request.Y, request.Width, request.Height),
            cancellationToken
        );
    }

    public ValueTask<ImageProcessingResult> ResizeAsync(
        Stream input,
        ResizeRequest request,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        return ProcessAsync(
            input,
            request.Output,
            (data, _) =>
                request.Width is null && request.Height is null
                || request.Width is < 1
                || request.Height is < 1
                || request is { Fit: ImageFit.Cover } and ({ Width: null } or { Height: null })
                    ? null
                    : Vips.Image.ThumbnailBuffer(
                        data,
                        request.Width ?? NoBound,
                        height: request.Height ?? NoBound,
                        size: Enums.Size.Down,
                        crop: request.Fit == ImageFit.Cover ? Enums.Interesting.Centre : Enums.Interesting.None,
                        failOn: Enums.FailOn.Error
                    ),
            cancellationToken
        );
    }

    public ValueTask<ImageProcessingResult> ConvertAsync(
        Stream input,
        ConvertRequest request,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        return ProcessAsync(
            input,
            request.Output,
            (data, _) =>
                Vips.Image.NewFromBuffer(data, access: Enums.Access.Random, failOn: Enums.FailOn.Error).Autorot(),
            cancellationToken
        );
    }

    // transform returns null for an invalid request; it runs after the header is checked.
    private async ValueTask<ImageProcessingResult> ProcessAsync(
        Stream input,
        ImageOutputOptions output,
        Func<byte[], Vips.Image, Vips.Image?> transform,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        if (output.Quality is < 1 or > 100)
        {
            return ImageProcessingResult.Fail(ImageProcessingFailure.InvalidRequest);
        }

        var limits = _options.Limits;
        if (input.CanSeek && input.Length - input.Position > limits.MaxInputBytes)
        {
            return ImageProcessingResult.Fail(ImageProcessingFailure.InputTooLarge);
        }

        var data = await ReadAsync(input, limits.MaxInputBytes, cancellationToken).ConfigureAwait(false);
        if (data is null)
        {
            return ImageProcessingResult.Fail(ImageProcessingFailure.InputTooLarge);
        }

        if (Sniff(data) is not { } source)
        {
            return ImageProcessingResult.Fail(ImageProcessingFailure.UnsupportedFormat);
        }

        var target = output.Format ?? source;
        var gated = target == ImageFormat.Avif;
        if (gated)
        {
            await _avifGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await Task.Run(
                    () => Run(data, target, output.Quality, transform, cancellationToken),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        finally
        {
            if (gated)
            {
                _ = _avifGate.Release();
            }
        }
    }

    private ImageProcessingResult Run(
        byte[] data,
        ImageFormat target,
        int? quality,
        Func<byte[], Vips.Image, Vips.Image?> transform,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            // Opening reads the header only (libvips decodes lazily), so the size is checked before any pixel is decoded.
            using var header = Vips.Image.NewFromBuffer(
                data,
                access: Enums.Access.Sequential,
                failOn: Enums.FailOn.Error
            );
            if (header.Width > _options.Limits.MaxWidth || header.Height > _options.Limits.MaxHeight)
            {
                return ImageProcessingResult.Fail(ImageProcessingFailure.DimensionsTooLarge);
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var image = transform(data, header);
            if (image is null)
            {
                return ImageProcessingResult.Fail(ImageProcessingFailure.InvalidRequest);
            }

            var encoded = Encode(image, target, quality);
            return ImageProcessingResult.Success(encoded, target, image.Width, image.Height);
        }
        catch (Vips.VipsException)
        {
            return ImageProcessingResult.Fail(ImageProcessingFailure.CorruptInput);
        }
    }

    private byte[] Encode(Vips.Image image, ImageFormat format, int? quality)
    {
        switch (format)
        {
            case ImageFormat.Jpeg:
                if (!image.HasAlpha())
                {
                    return image.JpegsaveBuffer(q: quality ?? 82, keep: Enums.ForeignKeep.None);
                }

                using (var flat = image.Flatten([255.0, 255.0, 255.0]))
                {
                    return flat.JpegsaveBuffer(q: quality ?? 82, keep: Enums.ForeignKeep.None);
                }

            case ImageFormat.Png:
                return image.PngsaveBuffer(keep: Enums.ForeignKeep.None);
            case ImageFormat.WebP:
                return image.WebpsaveBuffer(q: quality ?? 80, keep: Enums.ForeignKeep.None);
            default:
                return image.HeifsaveBuffer(
                    q: quality ?? 50,
                    compression: Enums.ForeignHeifCompression.Av1,
                    effort: _options.AvifEffort,
                    keep: Enums.ForeignKeep.None
                );
        }
    }

    // Reads at most limit bytes; null when the stream holds more.
    private static async ValueTask<byte[]?> ReadAsync(Stream input, long limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return buffer.ToArray();
    }

    internal static ImageFormat? Sniff(ReadOnlySpan<byte> data) =>
        data switch
        {
            [0xFF, 0xD8, 0xFF, ..] => ImageFormat.Jpeg,
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => ImageFormat.Png,
            [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] =>
                ImageFormat.WebP,
            [
                _,
                _,
                _,
                _,
                (byte)'f',
                (byte)'t',
                (byte)'y',
                (byte)'p',
                (byte)'a',
                (byte)'v',
                (byte)'i',
                (byte)'f'
                or (byte)'s',
                ..,
            ] => ImageFormat.Avif,
            _ => null,
        };
}
