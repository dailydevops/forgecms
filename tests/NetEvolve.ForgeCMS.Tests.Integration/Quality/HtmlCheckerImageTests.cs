extern alias AppHost;

namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using HtmlCheckerImage = AppHost::HtmlCheckerImage;

/// <summary>The pin guard of the Nu HTML Checker image in the AppHost (issue #63): tag and digest must be set before the resource starts.</summary>
public class HtmlCheckerImageTests
{
    private const string Digest = "sha256:0000000000000000000000000000000000000000000000000000000000000000";

    [Test]
    public async Task Reference_ValidPin_BuildsImageReference()
    {
        var reference = HtmlCheckerImage.Reference("latest", Digest);

        _ = await Assert.That(reference).IsEqualTo($"ghcr.io/validator/validator:latest@{Digest}");
    }

    [Test]
    public async Task Sha256_Digest_ReturnsTheHexWithoutPrefix() =>
        // Aspire's WithImageSHA256 adds "sha256:" itself; passing the prefix gave the reference "@sha256:sha256:..." (FailedToStart).
        await Assert.That(HtmlCheckerImage.Sha256(Digest)).IsEqualTo(new string('0', 64));

    [Test]
    public async Task Sha256_DigestWithoutPrefix_ReturnsItUnchanged() =>
        await Assert.That(HtmlCheckerImage.Sha256(new string('a', 64))).IsEqualTo(new string('a', 64));

    [Test]
    public async Task StartGuard_ValidPin_CompletesWithoutThrowing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var guard = HtmlCheckerImage.StartGuard("latest", Digest);

        await guard(null!, cancellationToken);
    }

    [Test]
    public async Task StartGuard_UnsetPin_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var guard = HtmlCheckerImage.StartGuard("UNSET", Digest);

        _ = await Assert.That(async () => await guard(null!, cancellationToken)).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task EnsurePinned_ValidPin_DoesNotThrow() =>
        await Assert.That(() => HtmlCheckerImage.EnsurePinned("latest", Digest)).ThrowsNothing();

    [Test]
    [Arguments("UNSET", Digest)]
    [Arguments("latest", "UNSET")]
    [Arguments("", Digest)]
    [Arguments("latest", "")]
    [Arguments(null, Digest)]
    [Arguments("latest", " ")]
    public async Task EnsurePinned_UnsetOrEmptyValue_Throws(string? tag, string? digest)
    {
        var exception = await Assert
            .That(() => HtmlCheckerImage.EnsurePinned(tag, digest))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(exception!.Message).Contains("not pinned").And.Contains("issue #63");
    }

    [Test]
    public async Task Reference_UnsetTag_Throws() =>
        await Assert.That(() => HtmlCheckerImage.Reference("UNSET", Digest)).Throws<InvalidOperationException>();
}
