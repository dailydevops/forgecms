namespace NetEvolve.ForgeCMS.Tests.Unit.FlatFile.Content;

using System.Text;
using NetEvolve.ForgeCMS.FlatFile.Content;

public class AtomicFileWriterTests
{
    [Test]
    public async Task Write_NewFileInMissingDirectory_CreatesFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var file = Path.Combine(dir.Path, "a", "b", "x.md");

        await AtomicFileWriter.WriteAsync(file, Encoding.UTF8.GetBytes("one"), cancellationToken);

        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo("one");
    }

    [Test]
    public async Task Write_ExistingFile_OverwritesAndLeavesNoTempFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var file = Path.Combine(dir.Path, "x.md");
        await File.WriteAllTextAsync(file, "old", cancellationToken);

        await AtomicFileWriter.WriteAsync(file, Encoding.UTF8.GetBytes("new"), cancellationToken);

        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo("new");
        _ = await Assert.That(Directory.GetFileSystemEntries(dir.Path).Length).IsEqualTo(1);
    }

    [Test]
    public async Task Write_Cancelled_KeepsOldContentAndLeavesNoTempFile(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dir = new TempDirectory();
        var file = Path.Combine(dir.Path, "x.md");
        await File.WriteAllTextAsync(file, "old", cancellationToken);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await AtomicFileWriter.WriteAsync(file, Encoding.UTF8.GetBytes("new"), cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(await File.ReadAllTextAsync(file, cancellationToken)).IsEqualTo("old");
        _ = await Assert.That(Directory.GetFileSystemEntries(dir.Path).Length).IsEqualTo(1);
    }

    [Test]
    public async Task Write_TargetIsDirectory_ThrowsAndLeavesNoTempFile()
    {
        using var dir = new TempDirectory();
        var target = Path.Combine(dir.Path, "x.md");
        _ = Directory.CreateDirectory(target);

        _ = await Assert
            .That(async () => await AtomicFileWriter.WriteAsync(target, Encoding.UTF8.GetBytes("new"), default))
            .Throws<IOException>();

        _ = await Assert.That(Directory.GetFileSystemEntries(dir.Path).Length).IsEqualTo(1);
    }
}
