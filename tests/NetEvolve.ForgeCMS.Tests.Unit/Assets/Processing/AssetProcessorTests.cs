namespace NetEvolve.ForgeCMS.Tests.Unit.Assets.Processing;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Assets.Processing.NetVips;
using NetEvolve.ForgeCMS.Hosting;
using Vips = global::NetVips;

public class AssetProcessorTests
{
    private static NetVipsAssetProcessor Processor(Action<AssetProcessingOptions>? configure = null)
    {
        var options = new AssetProcessingOptions();
        configure?.Invoke(options);
        return new NetVipsAssetProcessor(options.Validated());
    }

    // Synthetic image: a flat color, so the files stay tiny.
    private static MemoryStream Image(int width, int height, ImageFormat format = ImageFormat.Png, bool alpha = false)
    {
        using var image = Vips
            .Image.Black(width, height, alpha ? 4 : 3)
            .NewFromImage(alpha ? new double[] { 200, 50, 50, 128 } : new double[] { 200, 50, 50 });
        var bytes = format switch
        {
            ImageFormat.Jpeg => image.JpegsaveBuffer(),
            ImageFormat.WebP => image.WebpsaveBuffer(),
            ImageFormat.Avif => image.HeifsaveBuffer(compression: Vips.Enums.ForeignHeifCompression.Av1, effort: 0),
            _ => image.PngsaveBuffer(),
        };
        return new MemoryStream(bytes);
    }

    private static string Magic(ReadOnlyMemory<byte> content, ImageFormat format)
    {
        var s = content.Span;
        return format switch
        {
            ImageFormat.Jpeg when s[..3].SequenceEqual((byte[])[0xFF, 0xD8, 0xFF]) => "jpeg",
            ImageFormat.Png when s[..8].SequenceEqual((byte[])[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) =>
                "png",
            ImageFormat.WebP
                when System.Text.Encoding.ASCII.GetString(s[..4]) == "RIFF"
                    && System.Text.Encoding.ASCII.GetString(s[8..12]) == "WEBP" => "webp",
            ImageFormat.Avif
                when System.Text.Encoding.ASCII.GetString(s[4..8]) == "ftyp"
                    && System.Text.Encoding.ASCII.GetString(s[8..12]) == "avif" => "avif",
            _ => "other",
        };
    }

    private static ConvertRequest To(ImageFormat? format) => new(new ImageOutputOptions { Format = format });

    [Test]
    public async Task Crop_CutsTheAreaOut(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.CropAsync(Image(200, 100), new CropRequest(10, 20, 50, 40), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(result.IsSuccess).IsTrue();
            _ = await Assert.That(result.Width).IsEqualTo(50);
            _ = await Assert.That(result.Height).IsEqualTo(40);
            _ = await Assert.That(Magic(result.Content, result.Format!.Value)).IsEqualTo("png");
        }
    }

    [Test]
    [Arguments(-1, 0, 10, 10)]
    [Arguments(0, 0, 0, 10)]
    [Arguments(0, 0, 10, 0)]
    [Arguments(150, 0, 100, 10)]
    [Arguments(0, 95, 10, 10)]
    public async Task Crop_OutsideTheImage_IsInvalid(int x, int y, int w, int h, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.CropAsync(Image(200, 100), new CropRequest(x, y, w, h), cancellationToken);

        _ = await Assert.That(result.Failure).IsEqualTo(ImageProcessingFailure.InvalidRequest);
    }

    [Test]
    public async Task Resize_Inside_KeepsTheAspectRatio(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.ResizeAsync(Image(800, 400), new ResizeRequest { Width = 200 }, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(result.Width).IsEqualTo(200);
            _ = await Assert.That(result.Height).IsEqualTo(100);
        }
    }

    [Test]
    public async Task Resize_Cover_FillsTheBox(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();
        var request = new ResizeRequest
        {
            Width = 100,
            Height = 100,
            Fit = ImageFit.Cover,
        };

        var result = await processor.ResizeAsync(Image(800, 400), request, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(result.Width).IsEqualTo(100);
            _ = await Assert.That(result.Height).IsEqualTo(100);
        }
    }

    [Test]
    public async Task Resize_NeverEnlarges(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.ResizeAsync(Image(80, 40), new ResizeRequest { Width = 800 }, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(result.Width).IsEqualTo(80);
            _ = await Assert.That(result.Height).IsEqualTo(40);
        }
    }

    [Test]
    [Arguments(null, null, ImageFit.Inside)]
    [Arguments(0, 10, ImageFit.Inside)]
    [Arguments(10, -1, ImageFit.Inside)]
    [Arguments(10, null, ImageFit.Cover)]
    public async Task Resize_InvalidBox_IsInvalid(int? w, int? h, ImageFit fit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.ResizeAsync(
            Image(80, 40),
            new ResizeRequest
            {
                Width = w,
                Height = h,
                Fit = fit,
            },
            cancellationToken
        );

        _ = await Assert.That(result.Failure).IsEqualTo(ImageProcessingFailure.InvalidRequest);
    }

    [Test]
    [Arguments(ImageFormat.Png, ImageFormat.WebP)]
    [Arguments(ImageFormat.Png, ImageFormat.Avif)]
    [Arguments(ImageFormat.WebP, ImageFormat.Jpeg)]
    [Arguments(ImageFormat.Jpeg, ImageFormat.Png)]
    [Arguments(ImageFormat.Avif, ImageFormat.WebP)]
    public async Task Convert_WritesTheTargetFormat(
        ImageFormat from,
        ImageFormat to,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor(o => o.AvifEffort = 0);

        var result = await processor.ConvertAsync(Image(64, 48, from), To(to), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(result.IsSuccess).IsTrue();
            _ = await Assert.That(result.Format).IsEqualTo(to);
            _ = await Assert.That(Magic(result.Content, to)).IsNotEqualTo("other");
            _ = await Assert.That(result.Width).IsEqualTo(64);
            _ = await Assert.That(result.Height).IsEqualTo(48);
        }
    }

    [Test]
    public async Task Convert_WithoutFormat_KeepsTheSourceFormat(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.ConvertAsync(Image(64, 48, ImageFormat.Jpeg), To(null), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(result.Format).IsEqualTo(ImageFormat.Jpeg);
            _ = await Assert.That(result.ContentType).IsEqualTo("image/jpeg");
            _ = await Assert.That(Magic(result.Content, ImageFormat.Jpeg)).IsEqualTo("jpeg");
        }
    }

    [Test]
    public async Task Convert_TransparentPng_ToJpeg_Succeeds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.ConvertAsync(
            Image(32, 32, ImageFormat.Png, alpha: true),
            To(ImageFormat.Jpeg),
            cancellationToken
        );

        _ = await Assert.That(Magic(result.Content, ImageFormat.Jpeg)).IsEqualTo("jpeg");
    }

    [Test]
    public async Task Convert_Quality_ChangesTheSize(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();
        using var noise = Vips
            .Image.Gaussnoise(256, 256)
            .Bandjoin([Vips.Image.Gaussnoise(256, 256), Vips.Image.Gaussnoise(256, 256)]);
        var png = noise.Cast(Vips.Enums.BandFormat.Uchar).PngsaveBuffer();

        var low = await processor.ConvertAsync(
            new MemoryStream(png),
            new ConvertRequest(new ImageOutputOptions { Format = ImageFormat.WebP, Quality = 10 }),
            cancellationToken
        );
        var high = await processor.ConvertAsync(
            new MemoryStream(png),
            new ConvertRequest(new ImageOutputOptions { Format = ImageFormat.WebP, Quality = 95 }),
            cancellationToken
        );

        _ = await Assert.That(low.Content.Length).IsLessThan(high.Content.Length);
    }

    [Test]
    [Arguments(0)]
    [Arguments(101)]
    public async Task Convert_QualityOutOfRange_IsInvalid(int quality, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var result = await processor.ConvertAsync(
            Image(8, 8),
            new ConvertRequest(new ImageOutputOptions { Quality = quality }),
            cancellationToken
        );

        _ = await Assert.That(result.Failure).IsEqualTo(ImageProcessingFailure.InvalidRequest);
    }

    [Test]
    public async Task Convert_TooManyBytes_IsRefused(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor(o => o.Limits = new AssetProcessingLimits { MaxInputBytes = 16 });

        var seekable = await processor.ConvertAsync(Image(64, 64), To(null), cancellationToken);
        using var stream = new NonSeekable(Image(64, 64).ToArray());
        var open = await processor.ConvertAsync(stream, To(null), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(seekable.Failure).IsEqualTo(ImageProcessingFailure.InputTooLarge);
            _ = await Assert.That(open.Failure).IsEqualTo(ImageProcessingFailure.InputTooLarge);
        }
    }

    [Test]
    public async Task Convert_TooManyPixels_IsRefused(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor(o => o.Limits = new AssetProcessingLimits { MaxWidth = 100, MaxHeight = 100 });

        var wide = await processor.ConvertAsync(Image(101, 10), To(null), cancellationToken);
        var high = await processor.CropAsync(Image(10, 101), new CropRequest(0, 0, 5, 5), cancellationToken);
        var ok = await processor.ConvertAsync(Image(100, 100), To(null), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(wide.Failure).IsEqualTo(ImageProcessingFailure.DimensionsTooLarge);
            _ = await Assert.That(high.Failure).IsEqualTo(ImageProcessingFailure.DimensionsTooLarge);
            _ = await Assert.That(ok.IsSuccess).IsTrue();
        }
    }

    [Test]
    public async Task Convert_NotAnImage_IsUnsupported(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();

        var text = await processor.ConvertAsync(new MemoryStream("<svg/>"u8.ToArray()), To(null), cancellationToken);
        var empty = await processor.ConvertAsync(new MemoryStream(), To(null), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(text.Failure).IsEqualTo(ImageProcessingFailure.UnsupportedFormat);
            _ = await Assert.That(empty.Failure).IsEqualTo(ImageProcessingFailure.UnsupportedFormat);
        }
    }

    [Test]
    public async Task Convert_TruncatedImage_IsCorrupt(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();
        var png = Image(64, 64).ToArray();

        var result = await processor.ConvertAsync(
            new MemoryStream(png[..(png.Length / 2)]),
            To(ImageFormat.WebP),
            cancellationToken
        );

        _ = await Assert.That(result.Failure).IsEqualTo(ImageProcessingFailure.CorruptInput);
    }

    [Test]
    public async Task Convert_CanceledToken_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var processor = Processor();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await processor.ConvertAsync(Image(8, 8), To(null), cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task AddForgeAssetProcessing_RegistersTheProcessor(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = new ForgeCmsBuilder(services).AddForgeAssetProcessing(o =>
        {
            o.AvifEffort = 2;
            o.Threads = Vips.NetVips.Concurrency; // the setting is process wide: keep the current value
        });

        await using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IAssetProcessor>()).IsTypeOf<NetVipsAssetProcessor>();
    }

    private sealed class NonSeekable(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }
}
