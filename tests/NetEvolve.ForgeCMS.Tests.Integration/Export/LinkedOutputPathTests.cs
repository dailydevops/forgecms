namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

public class LinkedOutputPathTests
{
    private static async Task AssertRefusedAsync(
        ExportHost host,
        string directory,
        string linkedPart,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var ex = await Assert
            .That(() => host.ExportAsync(overwrite: true, directory: directory, cancellationToken: ct))
            .Throws<ArgumentException>();
        _ = await Assert.That(ex!.Message).Contains($"'{linkedPart}'");
    }

    [Test]
    public async Task Export_OutputBelowALinkedParent_IsRefusedAndNothingIsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var real = Directory.CreateDirectory(Path.Combine(host.Work, "real")).FullName;
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Work, "parent-link"), real);

        await AssertRefusedAsync(host, Path.Combine(host.Work, "parent-link", "site"), "parent-link", ct);

        _ = await Assert.That(Directory.GetFileSystemEntries(real)).IsEmpty();
    }

    [Test]
    public async Task Export_OutputBelowALinkedGrandParent_IsRefusedAndNothingIsWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var real = Directory.CreateDirectory(Path.Combine(host.Work, "real")).FullName;
        _ = Directory.CreateDirectory(Path.Combine(real, "inner"));
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Work, "grand-link"), real);

        await AssertRefusedAsync(host, Path.Combine(host.Work, "grand-link", "inner", "site"), "grand-link", ct);

        _ = await Assert.That(Directory.GetFileSystemEntries(Path.Combine(real, "inner"))).IsEmpty();
    }

    [Test]
    public async Task Export_DanglingLinkOnThePath_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var missing = Path.Combine(host.Work, "does-not-exist");
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Work, "dangling"), missing);

        await AssertRefusedAsync(host, Path.Combine(host.Work, "dangling", "site"), "dangling", ct);

        _ = await Assert.That(Directory.Exists(missing)).IsFalse();
    }

    [Test]
    public async Task Export_LinkIntoTheContentRoot_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var content = Directory.CreateTempSubdirectory("forgecms-export-content-").FullName;
        try
        {
            await using var host = await ExportHost.StartStandardAsync(
                configuration: new Dictionary<string, string?> { ["ForgeCms:ContentRoot"] = content },
                cancellationToken: ct
            );
            _ = Directory.CreateSymbolicLink(Path.Combine(host.Work, "to-content"), content);

            _ = await Assert
                .That(() =>
                    host.ExportAsync(
                        overwrite: true,
                        directory: Path.Combine(host.Work, "to-content", "site"),
                        cancellationToken: ct
                    )
                )
                .Throws<ArgumentException>();

            _ = await Assert.That(Directory.GetFileSystemEntries(content)).IsEmpty();
        }
        finally
        {
            Directory.Delete(content, true);
        }
    }

    [Test]
    public async Task Export_MessageNamesTheLinkedPart_Sanitized(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var real = Directory.CreateDirectory(Path.Combine(host.Work, "real")).FullName;
        _ = Directory.CreateSymbolicLink(Path.Combine(host.Work, "bad\nname"), real);

        var ex = await Assert
            .That(() =>
                host.ExportAsync(
                    overwrite: true,
                    directory: Path.Combine(host.Work, "bad\nname", "site"),
                    cancellationToken: ct
                )
            )
            .Throws<ArgumentException>();

        _ = await Assert.That(ex!.Message).DoesNotContain("\n");
    }

    [Test]
    public async Task Export_RelativeOutputBelowALink_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var real = Directory.CreateDirectory(Path.Combine(host.Work, "real")).FullName;
        var link = Path.Combine(host.Work, "rel-link");
        _ = Directory.CreateSymbolicLink(link, real);
        // A relative path is resolved against the current directory as text, so the link is part of the full path.
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Path.Combine(link, "site"));

        await AssertRefusedAsync(host, relative, "rel-link", ct);
    }

    [Test]
    public async Task Export_NotYetExistingLeafBelowARealDirectory_IsAllowed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        var target = Path.Combine(host.Work, "new-a", "new-b", "site");

        _ = await host.ExportAsync(directory: target, cancellationToken: ct);

        _ = await Assert.That(Directory.Exists(target)).IsTrue();
    }
}
