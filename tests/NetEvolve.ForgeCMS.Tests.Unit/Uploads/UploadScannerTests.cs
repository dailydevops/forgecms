namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;

public class UploadScannerTests
{
    private static byte[] Png => UploadSamples.Png.Bytes;

    [Test]
    public async Task NoScanner_Stores()
    {
        using var h = new UploadHarness();

        _ = await h.SaveAsync("media/a.png", Png, default);

        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(1);
    }

    [Test]
    public async Task CleanScanner_Stores_AndSeesPathVerifiedTypeAndFullContent()
    {
        byte[]? seen = null;
        long position = -1;
        var scanner = new ScriptedScanner(async c =>
        {
            position = c.Content.Position;
            using var copy = new MemoryStream();
            await c.Content.CopyToAsync(copy);
            seen = copy.ToArray();
            return new UploadScanResult(true);
        });
        using var h = new UploadHarness(scanners: [scanner]);

        _ = await h.SaveAsync("media/a.png", Png, default, "text/html");

        _ = await Assert.That(scanner.Calls).IsEqualTo(1);
        _ = await Assert.That(scanner.LastPath).IsEqualTo("media/a.png");
        _ = await Assert.That(scanner.LastContentType).IsEqualTo("image/png");
        _ = await Assert.That(position).IsEqualTo(0L);
        _ = await Assert.That(seen!.AsSpan().SequenceEqual(Png)).IsTrue();
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(1);
        _ = await Assert.That(h.Store.LastBytes!.AsSpan().SequenceEqual(Png)).IsTrue();
    }

    [Test]
    public async Task ScannerThatConsumesItsStream_DoesNotChangeWhatIsStored()
    {
        var scanner = new ScriptedScanner(async c =>
        {
            await c.Content.DisposeAsync();
            return new UploadScanResult(true);
        });
        using var h = new UploadHarness(scanners: [scanner]);

        _ = await h.SaveAsync("media/a.png", Png, default);

        _ = await Assert.That(h.Store.LastBytes!.AsSpan().SequenceEqual(Png)).IsTrue();
    }

    [Test]
    public async Task NotCleanScanner_Refuses_NothingStored_ReasonOnlyInLogSanitized()
    {
        var scanner = new ScriptedScanner(_ =>
            ValueTask.FromResult(new UploadScanResult(false, "Eicar\r\nFORGED log line " + new string('x', 2000)))
        );
        using var h = new UploadHarness(scanners: [scanner]);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.ScannerRejected);
        _ = await Assert.That(ex.Message.Contains("Eicar", StringComparison.Ordinal)).IsFalse();
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
        _ = await Assert.That(h.Events.Events).IsEmpty();
        var (_, _, message) = h.Logs.Entries.Single(e => e.Message.Contains("Eicar", StringComparison.Ordinal));
        _ = await Assert.That(message.Contains('\n', StringComparison.Ordinal)).IsFalse();
        _ = await Assert.That(message.Contains('\r', StringComparison.Ordinal)).IsFalse();
        _ = await Assert.That(message.Length < 1000).IsTrue();
    }

    [Test]
    public async Task DefaultResult_CountsAsNotClean()
    {
        var scanner = new ScriptedScanner(_ => ValueTask.FromResult(default(UploadScanResult)));
        using var h = new UploadHarness(scanners: [scanner]);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.ScannerRejected);
    }

    [Test]
    public async Task ThrowingScanner_FailsClosed_ErrorInLog()
    {
        var scanner = new ScriptedScanner(_ => throw new InvalidOperationException("scanner down"));
        using var h = new UploadHarness(scanners: [scanner]);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.ScannerUnavailable);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
        _ = await Assert.That(h.Logs.Entries.Any(e => e.Level == LogLevel.Error)).IsTrue();
    }

    [Test]
    public async Task ScannerThatThrowsAfterAwait_FailsClosed()
    {
        var scanner = new ScriptedScanner(async _ =>
        {
            await Task.Yield();
            throw new IOException("socket closed");
        });
        using var h = new UploadHarness(scanners: [scanner]);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.ScannerUnavailable);
    }

    [Test]
    public async Task ScannerThatHonorsCancellation_TimesOut_FailsClosed()
    {
        var scanner = new ScriptedScanner(async c =>
        {
            await Task.Delay(Timeout.Infinite, c.Token);
            return new UploadScanResult(true);
        });
        using var h = new UploadHarness(o => o.Uploads.ScannerTimeout = TimeSpan.FromMilliseconds(100), [scanner]);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.ScannerUnavailable);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
    }

    [Test]
    public async Task ScannerThatIgnoresCancellation_TimesOut_FailsClosed()
    {
        using var release = new SemaphoreSlim(0);
        var scanner = new ScriptedScanner(async _ =>
        {
            await release.WaitAsync();
            return new UploadScanResult(true);
        });
        using var h = new UploadHarness(o => o.Uploads.ScannerTimeout = TimeSpan.FromMilliseconds(100), [scanner]);

        var ex = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();
        _ = release.Release();

        _ = await Assert.That(ex!.Reason).IsEqualTo(UploadRejectionReason.ScannerUnavailable);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
    }

    [Test]
    public async Task CallerCancellation_Propagates_AndIsNotAScannerFailure()
    {
        using var cts = new CancellationTokenSource();
        var scanner = new ScriptedScanner(async c =>
        {
            // The caller gives up while the scanner works.
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, c.Token);
            return new UploadScanResult(true);
        });
        using var h = new UploadHarness(scanners: [scanner]);

        _ = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, cts.Token, "image/png"))
            .Throws<OperationCanceledException>();
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
        _ = await Assert.That(h.Logs.Entries.Any(e => e.Level == LogLevel.Error)).IsFalse();
    }

    [Test]
    public async Task SeveralScanners_AllMustPass_StopsAtTheFirstFailure()
    {
        var first = new ScriptedScanner(_ => ValueTask.FromResult(new UploadScanResult(true)));
        var second = new ScriptedScanner(_ => ValueTask.FromResult(new UploadScanResult(false, "no")));
        var third = new ScriptedScanner(_ => ValueTask.FromResult(new UploadScanResult(true)));
        using var h = new UploadHarness(scanners: [first, second, third]);

        _ = await Assert
            .That(async () => await h.SaveAsync("media/a.png", Png, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(first.Calls).IsEqualTo(1);
        _ = await Assert.That(second.Calls).IsEqualTo(1);
        _ = await Assert.That(third.Calls).IsEqualTo(0);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(0);
    }

    [Test]
    public async Task SeveralScanners_AllClean_Stores()
    {
        var first = new ScriptedScanner(_ => ValueTask.FromResult(new UploadScanResult(true)));
        var second = new ScriptedScanner(_ => ValueTask.FromResult(new UploadScanResult(true)));
        using var h = new UploadHarness(scanners: [first, second]);

        _ = await h.SaveAsync("media/a.png", Png, default);

        _ = await Assert.That(first.Calls + second.Calls).IsEqualTo(2);
        _ = await Assert.That(h.Store.SaveCalls).IsEqualTo(1);
    }

    [Test]
    public async Task Scanner_RunsOnlyAfterPathTypeAndSizeChecks()
    {
        const string path = "media/a.png";
        var scanner = new ScriptedScanner(_ => ValueTask.FromResult(new UploadScanResult(true)));
        using var h = new UploadHarness(o => o.Uploads.MaxBytes = 50, [scanner]);

        _ = await Assert
            .That(async () => await h.SaveAsync(path, UploadSamples.Pdf.Bytes, default))
            .Throws<UploadRejectedException>();
        _ = await Assert
            .That(async () => await h.SaveAsync(path, UploadSamples.Padded(UploadSamples.Png, 51), default))
            .Throws<UploadRejectedException>();
        _ = await Assert
            .That(async () => await h.SaveAsync("img/a.png", UploadSamples.Png.Bytes, default))
            .Throws<UploadRejectedException>();

        _ = await Assert.That(scanner.Calls).IsEqualTo(0);
    }
}
