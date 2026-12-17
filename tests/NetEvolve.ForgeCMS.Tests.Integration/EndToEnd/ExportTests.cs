namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

/// <summary>The sample started as a real process with <c>--export</c>: exit codes, written files and refusals.</summary>
[NotInParallel("EndToEnd")]
public class ExportTests
{
    private const int Success = 0;
    private const int InvalidArguments = 2;
    private const int Refused = 3;

    [Test]
    public async Task Export_IntoAnEmptyDirectory_WritesTheSiteAndNoDraft(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var sample = new SampleProcess();

        var result = await sample.RunAsync("Production", cancellationToken, "--export", sample.Target);

        _ = await Assert.That(result.ExitCode).IsEqualTo(Success).Because(result.ToString());
        var files = SampleProcess.Files(sample.Target);
        _ = await Assert.That(files).Contains("index.html");
        _ = await Assert.That(files).Contains("about/index.html");
        _ = await Assert.That(files).Contains("guide/index.html");
        _ = await Assert.That(files).Contains("posts/first-post/index.html");
        _ = await Assert.That(files).Contains("media/logo.png");
        _ = await Assert.That(files).Contains("team/photo.png");
        _ = await Assert.That(files.Any(f => f.StartsWith("secret", StringComparison.Ordinal))).IsFalse();
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(sample.Target, "index.html"), cancellationToken))
            .Contains("Welcome to the e2e start page.");
        _ = await Assert
            .That(await File.ReadAllBytesAsync(Path.Combine(sample.Target, "media", "logo.png"), cancellationToken))
            .IsEquivalentTo(SiteContent.Png);
        _ = await Assert.That(result.Output).Contains("Export finished:");
        _ = await Assert.That(result.Output).Contains(" 0 failed.");
        _ = await Assert.That(result.Output).DoesNotContain(sample.Base);
        _ = await Assert.That(result.Output).DoesNotContain("Physical path");
    }

    [Test]
    public async Task Export_InDevelopmentWithTheDevelopmentSignIn_NeverWritesADraft(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var sample = new SampleProcess();

        var result = await sample.RunAsync("Development", cancellationToken, "--export", sample.Target);

        _ = await Assert.That(result.ExitCode).IsEqualTo(Success).Because(result.ToString());
        var files = SampleProcess.Files(sample.Target);
        _ = await Assert.That(files).Contains("index.html");
        foreach (var file in files)
        {
            _ = await Assert.That(file).DoesNotContain("secret");
            if (file.EndsWith(".html", StringComparison.Ordinal))
            {
                var text = await File.ReadAllTextAsync(Path.Combine(sample.Target, file), cancellationToken);
                _ = await Assert.That(text).DoesNotContain("Draft body marker");
            }
        }
    }

    [Test]
    public async Task Export_TargetInsideTheContentRoot_IsRefusedAndWritesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var sample = new SampleProcess();
        var before = SampleProcess.Files(sample.Root);
        var inside = Path.Combine(sample.Root, "exported");

        var result = await sample.RunAsync("Production", cancellationToken, "--export", inside);

        _ = await Assert.That(result.ExitCode).IsEqualTo(Refused).Because(result.ToString());
        _ = await Assert.That(result.Errors).Contains("Export refused:");
        _ = await Assert.That(Directory.Exists(inside)).IsFalse();
        _ = await Assert.That(SampleProcess.Files(sample.Root)).IsEquivalentTo(before);
    }

    [Test]
    public async Task Export_NonEmptyTargetWithoutOverwrite_IsRefusedAndTouchesNothing(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var sample = new SampleProcess();
        SiteContent.Write(sample.Target, "index.html", "existing");
        SiteContent.Write(sample.Target, "keep.txt", "foreign");

        var result = await sample.RunAsync("Production", cancellationToken, "--export", sample.Target);

        _ = await Assert.That(result.ExitCode).IsEqualTo(Refused).Because(result.ToString());
        _ = await Assert.That(SampleProcess.Files(sample.Target)).IsEquivalentTo(["index.html", "keep.txt"]);
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(sample.Target, "index.html"), cancellationToken))
            .IsEqualTo("existing");
    }

    [Test]
    public async Task Export_NonEmptyTargetWithOverwrite_OverwritesAndKeepsForeignFiles(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var sample = new SampleProcess();
        SiteContent.Write(sample.Target, "index.html", "existing");
        SiteContent.Write(sample.Target, "keep.txt", "foreign");

        var result = await sample.RunAsync("Production", cancellationToken, "--export", sample.Target, "--overwrite");

        _ = await Assert.That(result.ExitCode).IsEqualTo(Success).Because(result.ToString());
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(sample.Target, "index.html"), cancellationToken))
            .Contains("Welcome to the e2e start page.");
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(sample.Target, "keep.txt"), cancellationToken))
            .IsEqualTo("foreign");
    }

    [Test]
    [Arguments("--export")]
    [Arguments("--export|")]
    [Arguments("--export|  ")]
    [Arguments("--export|--overwrite")]
    [Arguments("--export|{target}|--export|{target}")]
    [Arguments("--overwrite")]
    public async Task Export_InvalidArguments_ExitWithTheInvalidCodeAndWriteNothing(
        string joined,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(joined);
        using var sample = new SampleProcess();
        var resolved = joined.Replace("{target}", sample.Target, StringComparison.Ordinal).Split('|');

        var result = await sample.RunAsync("Production", cancellationToken, resolved);

        _ = await Assert.That(result.ExitCode).IsEqualTo(InvalidArguments).Because(result.ToString());
        _ = await Assert.That(result.Errors).Contains("Invalid arguments:");
        _ = await Assert.That(Directory.Exists(sample.Target)).IsFalse();
    }
}
