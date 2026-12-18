namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;

public class UploadValidationTests
{
    private static async Task AssertRefusedAsync(
        UploadHarness h,
        string path,
        byte[] bytes,
        UploadRejectionReason reason
    )
    {
        var ex = await Assert
            .That(async () => await h.SaveAsync(path, bytes, default))
            .Throws<UploadRejectedException>();
        _ = await Assert.That(ex!.Reason).IsEqualTo(reason);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
        _ = await Assert.That(h.Events.Events).IsEmpty();
    }

    [Test]
    [MethodDataSource(nameof(ValidSamples))]
    public async Task Save_ValidSignature_StoresWithTypeDerivedFromSignature(string name)
    {
        var sample = UploadSamples.Get(name);
        using var h = new UploadHarness();

        // The client claims a harmful type; it is ignored.
        var info = await h.SaveAsync($"media/ok.{sample.Extension}", sample.Bytes, default, "text/html");

        _ = await Assert.That(info.ContentType).IsEqualTo(sample.ContentType);
        _ = await Assert.That(h.Store.LastContentType).IsEqualTo(sample.ContentType);
        _ = await Assert.That(h.Store.LastBytes!.AsSpan().SequenceEqual(sample.Bytes)).IsTrue();
    }

    [Test]
    public async Task Save_Jpeg_AcceptsBothExtensions()
    {
        using var h = new UploadHarness();

        _ = await h.SaveAsync("media/a.jpeg", UploadSamples.Jpeg.Bytes, default);
        _ = await h.SaveAsync("media/b.jpg", UploadSamples.Jpeg.Bytes, default);

        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(2);
    }

    [Test]
    [MethodDataSource(nameof(MismatchedPairs))]
    public async Task Save_SignatureOfAnotherAllowedType_IsRefused(string byExtensionName, string contentName)
    {
        var byExtension = UploadSamples.Get(byExtensionName);
        var content = UploadSamples.Get(contentName);
        using var h = new UploadHarness();

        await AssertRefusedAsync(
            h,
            $"media/x.{byExtension.Extension}",
            content.Bytes,
            UploadRejectionReason.SignatureMismatch
        );
    }

    [Test]
    [MethodDataSource(nameof(TruncatedFiles))]
    public async Task Save_TruncatedFile_IsRefused(string name, int length)
    {
        var sample = UploadSamples.Get(name);
        using var h = new UploadHarness();

        await AssertRefusedAsync(
            h,
            $"media/x.{sample.Extension}",
            sample.Bytes[..length],
            UploadRejectionReason.SignatureMismatch
        );
    }

    [Test]
    [Arguments("media/x.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>")]
    [Arguments("media/x.png", "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>")]
    [Arguments("media/x.png", "<html><script>alert(1)</script></html>")]
    [Arguments("media/x.pdf", "<?php system($_GET['c']); ?>")]
    public async Task Save_ScriptContent_IsRefused(string path, string content)
    {
        using var h = new UploadHarness();

        var ex = await Assert
            .That(async () => await h.SaveAsync(path, System.Text.Encoding.UTF8.GetBytes(content), default))
            .Throws<UploadRejectedException>();
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
        _ = await Assert
            .That(ex!.Reason is UploadRejectionReason.UnsupportedType or UploadRejectionReason.SignatureMismatch)
            .IsTrue();
    }

    [Test]
    [Arguments("media/x.svg")]
    [Arguments("media/x.SVG")]
    [Arguments("media/x.svgz")]
    [Arguments("media/x.html")]
    [Arguments("media/x.php")]
    [Arguments("media/x.exe")]
    [Arguments("media/x.png.php")]
    [Arguments("media/x.png.")]
    [Arguments("media/x")]
    [Arguments("media/png")]
    [Arguments("media/x.bmp")]
    [Arguments("media/x.ico")]
    public async Task Save_ExtensionNotAllowed_IsRefusedEvenWithPngBytes(string path)
    {
        using var h = new UploadHarness();

        await AssertRefusedAsync(h, path, UploadSamples.Png.Bytes, UploadRejectionReason.UnsupportedType);
    }

    [Test]
    [Arguments("media/A.PNG")]
    [Arguments("media/a.Png")]
    [Arguments("media/x.php.png")]
    [Arguments("media/x.png.png")]
    [Arguments("media/sub/dir/a.png")]
    public async Task Save_UpperCaseAndDoubleExtension_UsesTheLastExtension(string path)
    {
        using var h = new UploadHarness();

        var info = await h.SaveAsync(path, UploadSamples.Png.Bytes, default);

        // The handler validates; it does not rename.
        _ = await Assert.That(info.Path.Value).IsEqualTo(path);
        _ = await Assert.That(info.ContentType).IsEqualTo("image/png");
    }

    [Test]
    public async Task Save_UpperCaseExtensionWithWrongContent_IsRefused()
    {
        using var h = new UploadHarness();

        await AssertRefusedAsync(h, "media/A.PNG", UploadSamples.Pdf.Bytes, UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    [Arguments("img/a.png")]
    [Arguments("a.png")]
    [Arguments("Media/a.png")]
    [Arguments("MEDIA/a.png")]
    [Arguments("mediax/a.png")]
    [Arguments("docs/media/a.png")]
    public async Task Save_OutsideMedia_IsRefused(string path)
    {
        using var h = new UploadHarness();

        await AssertRefusedAsync(h, path, UploadSamples.Png.Bytes, UploadRejectionReason.PathNotAllowed);
    }

    [Test]
    public async Task Save_AvifWithoutAvifBrand_IsRefused()
    {
        using var h = new UploadHarness();
        byte[] heic = [0, 0, 0, 24, .. "ftypheic"u8, 0, 0, 0, 0, .. "heicmif1"u8];

        await AssertRefusedAsync(h, "media/x.avif", heic, UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_AvifWithCompatibleBrandOnly_IsAccepted()
    {
        using var h = new UploadHarness();
        byte[] file = [0, 0, 0, 24, .. "ftypmif1"u8, 0, 0, 0, 0, .. "miafavis"u8];

        var info = await h.SaveAsync("media/x.avif", file, default);

        _ = await Assert.That(info.ContentType).IsEqualTo("image/avif");
    }

    [Test]
    [Arguments(0u)]
    [Arguments(1u)]
    [Arguments(8u)]
    [Arguments(15u)]
    [Arguments(18u)] // brand list not a multiple of four
    [Arguments(25u)]
    [Arguments(uint.MaxValue)]
    [Arguments(257u)] // beyond the parsing bound
    public async Task Save_AvifWithBadBoxSize_IsRefused(uint size)
    {
        using var h = new UploadHarness();
        var file = UploadSamples.Padded(UploadSamples.Avif, 400);
        file[0] = (byte)(size >> 24);
        file[1] = (byte)(size >> 16);
        file[2] = (byte)(size >> 8);
        file[3] = (byte)size;

        await AssertRefusedAsync(h, "media/x.avif", file, UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_AvifBrandOutsideTheDeclaredBox_IsRefused()
    {
        using var h = new UploadHarness();
        // Box ends after the minor version (16 bytes); an "avif" brand that follows lies outside the box.
        byte[] file = [0, 0, 0, 16, .. "ftypmif1"u8, 0, 0, 0, 0, .. "avifavif"u8];

        await AssertRefusedAsync(h, "media/x.avif", file, UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_WebPWithoutWebPFormTag_IsRefused()
    {
        using var h = new UploadHarness();
        byte[] wav = [.. "RIFF"u8, 0x1A, 0, 0, 0, .. "WAVEfmt "u8];

        await AssertRefusedAsync(h, "media/x.webp", wav, UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_PdfSignatureNotAtOffsetZero_IsRefused()
    {
        using var h = new UploadHarness();

        await AssertRefusedAsync(h, "media/x.pdf", [.. "\n%PDF-1.7"u8], UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_Gif88a_IsRefused()
    {
        using var h = new UploadHarness();

        await AssertRefusedAsync(h, "media/x.gif", [.. "GIF88a"u8], UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_Empty_IsRefused()
    {
        using var h = new UploadHarness();

        await AssertRefusedAsync(h, "media/x.png", [], UploadRejectionReason.SignatureMismatch);
    }

    [Test]
    public async Task Save_AtTheLimit_IsAccepted_OneOverIsRefused()
    {
        using var h = new UploadHarness(o => o.Uploads.MaxBytes = 100);

        _ = await h.SaveAsync("media/ok.png", UploadSamples.Padded(UploadSamples.Png, 100), default);
        var ex = await Assert
            .That(async () => await h.SaveAsync("media/big.png", UploadSamples.Padded(UploadSamples.Png, 101), default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.TooLarge);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(1);
    }

    [Test]
    public async Task Save_UnknownLengthStream_ReadsAtMostLimitPlusOneByte()
    {
        using var h = new UploadHarness(o => o.Uploads.MaxBytes = 1024);
        using var endless = new EndlessStream(seekable: false);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/big.png", endless, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.TooLarge);
        _ = await Assert.That(endless.BytesRead).IsEqualTo(1025L);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
    }

    [Test]
    public async Task Save_SeekableStreamOverTheLimit_IsRefusedWithoutReading()
    {
        using var h = new UploadHarness(o => o.Uploads.MaxBytes = 1024);
        using var endless = new EndlessStream(seekable: true);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/big.png", endless, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.TooLarge);
        _ = await Assert.That(endless.BytesRead).IsEqualTo(0L);
    }

    [Test]
    public async Task Save_StreamNotAtStart_ValidatesFromCurrentPosition()
    {
        using var h = new UploadHarness();
        var stream = new MemoryStream([0xFF, 0xFF, .. UploadSamples.Png.Bytes]) { Position = 2 };

        var info = await h.SaveAsync("media/a.png", stream, default);

        _ = await Assert.That(info.ContentType).IsEqualTo("image/png");
        _ = await Assert.That(h.Store.LastBytes!.AsSpan().SequenceEqual(UploadSamples.Png.Bytes)).IsTrue();
    }

    [Test]
    public async Task Save_WithoutPermission_IsDeniedBeforeAnyContentCheck()
    {
        var scanner = new ScriptedScanner(_ => default);
        using var h = new UploadHarness(scanners: [scanner], authorizer: new FixedRightsAuthorizer([]));

        _ = await Assert
            .That(async () => await h.SaveAsync("img/evil.svg", [1, 2, 3], default))
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(scanner.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task Save_Refused_LogsSanitizedPathAndNoUserFacingData()
    {
        using var h = new UploadHarness();

        _ = await Assert
            .That(async () => await h.SaveAsync("media/evil\r\nFORGED.png", UploadSamples.Pdf.Bytes, default))
            .Throws<UploadRejectedException>();

        var (_, _, message) = h.Logs.Entries.Single(e =>
            e.Message.Contains("refused", StringComparison.OrdinalIgnoreCase)
        );
        _ = await Assert.That(message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        _ = await Assert.That(message.Contains('\r', StringComparison.Ordinal)).IsFalse();
        _ = await Assert.That(message).Contains("SignatureMismatch");
    }

    [Test]
    public async Task Save_RefusedMessage_CarriesNoRequestData()
    {
        using var h = new UploadHarness();

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/secret-name.png", UploadSamples.Pdf.Bytes, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Message.Contains("secret-name", StringComparison.Ordinal)).IsFalse();
    }

    public static IEnumerable<Func<string>> ValidSamples() =>
        UploadSamples.All.Select(s => (Func<string>)(() => s.Name));

    public static IEnumerable<Func<(string, string)>> MismatchedPairs()
    {
        foreach (var byExtension in UploadSamples.OnePerType)
        {
            foreach (var content in UploadSamples.All)
            {
                if (content.ContentType != byExtension.ContentType)
                {
                    yield return () => (byExtension.Name, content.Name);
                }
            }
        }
    }

    public static IEnumerable<Func<(string, int)>> TruncatedFiles()
    {
        foreach (var sample in UploadSamples.All)
        {
            for (var length = 0; length < sample.MinLength; length++)
            {
                var (name, l) = (sample.Name, length);
                yield return () => (name, l);
            }
        }
    }
}
