namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class ProtectedDirectoryExportTests
{
    private sealed class StubProvider(Func<IReadOnlyCollection<string>> directories) : IProtectedDirectoryProvider
    {
        public IReadOnlyCollection<string> GetProtectedDirectories() => directories();
    }

    private static Task<ExportHost> HostWith(Func<IReadOnlyCollection<string>> directories, CancellationToken ct) =>
        ExportHost.StartStandardAsync(
            configureServices: (s, _) => s.AddSingleton<IProtectedDirectoryProvider>(new StubProvider(directories)),
            cancellationToken: ct
        );

    private static string NewDir() => Directory.CreateTempSubdirectory("forgecms-protected-").FullName;

    [Test]
    public async Task Export_WithoutAProvider_IsRefusedAndNothingIsCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, _) => s.RemoveAll<IProtectedDirectoryProvider>(),
            cancellationToken: ct
        );

        var ex = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();

        _ = await Assert.That(ex!.Message).Contains(nameof(IProtectedDirectoryProvider));
        _ = await Assert.That(Directory.Exists(host.Output)).IsFalse();
    }

    [Test]
    public async Task Export_TargetEqualBelowOrAboveAnAnnouncedDirectory_IsRefusedAndNothingIsWritten(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var protectedDir = NewDir();
        try
        {
            await using var host = await HostWith(() => [protectedDir], ct);
            var below = Path.Combine(protectedDir, "sub", "out");
            var candidates = new[]
            {
                protectedDir,
                protectedDir + Path.DirectorySeparatorChar,
                Path.Combine(protectedDir, "x", ".."),
                Path.Combine(protectedDir, "."),
                below,
                Path.GetDirectoryName(protectedDir)!,
            };

            foreach (var candidate in candidates)
            {
                _ = await Assert
                    .That(() => host.ExportAsync(overwrite: true, directory: candidate, cancellationToken: ct))
                    .Throws<ArgumentException>();
            }

            _ = await Assert.That(Directory.GetFileSystemEntries(protectedDir)).IsEmpty();
        }
        finally
        {
            Directory.Delete(protectedDir, true);
        }
    }

    [Test]
    public async Task Export_SiblingWithTheSamePrefix_IsNotRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var protectedDir = NewDir();
        var sibling = protectedDir + "2";
        try
        {
            await using var host = await HostWith(() => [protectedDir], ct);

            var result = await host.ExportAsync(directory: sibling, cancellationToken: ct);

            _ = await Assert.That(result.Exported).IsNotEmpty();
            _ = await Assert.That(Directory.GetFileSystemEntries(protectedDir)).IsEmpty();
        }
        finally
        {
            Directory.Delete(protectedDir, true);
            if (Directory.Exists(sibling))
            {
                Directory.Delete(sibling, true);
            }
        }
    }

    [Test]
    public async Task Export_CaseVariantOfAnAnnouncedDirectory_FollowsTheOutputPathsRule(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var protectedDir = NewDir();
        var variant = Path.Combine(
            Path.GetDirectoryName(protectedDir)!,
            Path.GetFileName(protectedDir).ToUpperInvariant()
        );
        try
        {
            await using var host = await HostWith(() => [protectedDir], ct);
            if (OperatingSystem.IsWindows())
            {
                _ = await Assert
                    .That(() => host.ExportAsync(overwrite: true, directory: variant, cancellationToken: ct))
                    .Throws<ArgumentException>();
            }
            else
            {
                // Case-sensitive file system: a differently cased name is a different directory.
                _ = await host.ExportAsync(directory: variant, cancellationToken: ct);
                _ = await Assert.That(Directory.GetFileSystemEntries(protectedDir)).IsEmpty();
            }
        }
        finally
        {
            Directory.Delete(protectedDir, true);
            if (Directory.Exists(variant) && !OperatingSystem.IsWindows())
            {
                Directory.Delete(variant, true);
            }
        }
    }

    [Test]
    public async Task Export_TargetThatIsOrLiesBehindALinkIntoAnAnnouncedDirectory_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            Skip.Test("Creating symbolic links needs privileges on Windows.");
            return;
        }

        var protectedDir = NewDir();
        try
        {
            await using var host = await HostWith(() => [protectedDir], ct);
            var link = Path.Combine(host.Work, "link");
            _ = Directory.CreateSymbolicLink(link, protectedDir);

            _ = await Assert
                .That(() => host.ExportAsync(overwrite: true, directory: link, cancellationToken: ct))
                .Throws<ArgumentException>();
            _ = await Assert
                .That(() =>
                    host.ExportAsync(overwrite: true, directory: Path.Combine(link, "out"), cancellationToken: ct)
                )
                .Throws<ArgumentException>();
            _ = await Assert.That(Directory.GetFileSystemEntries(protectedDir)).IsEmpty();
        }
        finally
        {
            Directory.Delete(protectedDir, true);
        }
    }

    [Test]
    public async Task Export_ContentRootSetOnlyInCode_WithTheFlatFileStore_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, _) =>
                s.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(o => o.ContentRoot = fixture.Root),
            cancellationToken: ct
        );

        _ = await Assert
            .That(() => host.ExportAsync(overwrite: true, directory: fixture.Root, cancellationToken: ct))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() =>
                host.ExportAsync(overwrite: true, directory: Path.Combine(fixture.Root, "out"), cancellationToken: ct)
            )
            .Throws<ArgumentException>();
        _ = await Assert.That(Directory.GetFileSystemEntries(fixture.Root).Length).IsEqualTo(1);
    }

    [Test]
    public async Task Export_ProviderThatThrows_IsRefusedWithoutThePathAndNothingIsCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var secret = Path.Combine(Path.GetTempPath(), "forgecms-secret-" + Guid.NewGuid().ToString("N"));
        await using var host = await HostWith(() => throw new IOException("cannot read " + secret), ct);

        var ex = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();

        _ = await Assert.That(ex!.Message).DoesNotContain(secret);
        _ = await Assert.That(Directory.Exists(host.Output)).IsFalse();
    }

    [Test]
    public async Task Export_FlatFileProviderWithAMissingRoot_IsRefusedAndNothingIsCreated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var missing = Path.Combine(Path.GetTempPath(), "forgecms-missing-" + Guid.NewGuid().ToString("N"));
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, _) =>
                s.AddForgeCms().UseTempAuditDirectory().AddFlatFileStore(o => o.ContentRoot = missing),
            cancellationToken: ct
        );

        var ex = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();

        _ = await Assert.That(ex!.Message).DoesNotContain(missing);
        _ = await Assert.That(Directory.Exists(host.Output)).IsFalse();
    }

    [Test]
    public async Task Export_ProviderReturningAnInvalidEntry_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var entry in new string?[] { null, string.Empty, "  ", "relative/dir" })
        {
            await using var host = await HostWith(() => [entry!], ct);

            _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();
            _ = await Assert.That(Directory.Exists(host.Output)).IsFalse();
        }
    }

    [Test]
    public async Task Export_ProviderReturningNull_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HostWith(() => null!, ct);

        _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();
        _ = await Assert.That(Directory.Exists(host.Output)).IsFalse();
    }

    [Test]
    public async Task Export_ProviderThatCannotBeCreated_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            configureServices: (s, _) =>
                s.AddSingleton<IProtectedDirectoryProvider>(_ => throw new InvalidOperationException("boom")),
            cancellationToken: ct
        );

        _ = await Assert.That(() => host.ExportAsync(cancellationToken: ct)).Throws<InvalidOperationException>();
        _ = await Assert.That(Directory.Exists(host.Output)).IsFalse();
    }

    [Test]
    public async Task Export_TargetContainingAForgecmsYaml_IsRefusedEvenWithOverwrite(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);
        _ = Directory.CreateDirectory(host.Output);
        var yaml = Path.Combine(host.Output, "forgecms.yaml");
        await File.WriteAllTextAsync(yaml, "site: {}", ct);

        _ = await Assert
            .That(() => host.ExportAsync(overwrite: true, cancellationToken: ct))
            .Throws<ArgumentException>();
        _ = await Assert.That(Directory.GetFileSystemEntries(host.Output).Length).IsEqualTo(1);
    }
}
