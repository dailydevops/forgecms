namespace NetEvolve.ForgeCMS.Tests.Unit.Assets.Processing;

using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Assets.Processing.NetVips;

public class AssetProcessingContractTests
{
    [Test]
    public async Task Limits_Default_AreDocumented(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var limits = AssetProcessingLimits.Default;

        using (Assert.Multiple())
        {
            _ = await Assert.That(limits.MaxInputBytes).IsEqualTo(25L * 1024 * 1024);
            _ = await Assert.That(limits.MaxWidth).IsEqualTo(8192);
            _ = await Assert.That(limits.MaxHeight).IsEqualTo(8192);
        }
    }

    [Test]
    public async Task Result_Success_CarriesTheImage(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = ImageProcessingResult.Success(new byte[] { 1, 2, 3 }, ImageFormat.Avif, 4, 5);

        _ = await Verify(
            new
            {
                result.IsSuccess,
                result.Failure,
                result.Format,
                result.ContentType,
                result.Width,
                result.Height,
                Length = result.Content.Length,
            }
        );
    }

    [Test]
    public async Task Result_Fail_CarriesTheReason(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = ImageProcessingResult.Fail(ImageProcessingFailure.DimensionsTooLarge);

        _ = await Verify(
            new
            {
                result.IsSuccess,
                result.Failure,
                result.Format,
                result.ContentType,
                result.Width,
                result.Height,
                Length = result.Content.Length,
            }
        );
    }

    [Test]
    [Arguments(-1, null, 1)]
    [Arguments(10, null, 1)]
    [Arguments(4, 0, 1)]
    [Arguments(4, null, 0)]
    public async Task Options_Invalid_Throw(int effort, int? threads, int avif, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = new AssetProcessingOptions
        {
            AvifEffort = effort,
            Threads = threads,
            MaxConcurrentAvifEncodes = avif,
        };

        _ = await Assert.That(() => options.Validated()).Throws<ArgumentException>();
    }

    [Test]
    public async Task Options_Limits_MustBePositive(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = new AssetProcessingOptions { Limits = new AssetProcessingLimits { MaxWidth = 0 } };

        _ = await Assert.That(() => options.Validated()).Throws<ArgumentException>();
    }

    [Test]
    public async Task Options_Default_AreValid(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var options = new AssetProcessingOptions().Validated();

        using (Assert.Multiple())
        {
            _ = await Assert.That(options.AvifEffort).IsEqualTo(4);
            _ = await Assert.That(options.MaxConcurrentAvifEncodes).IsEqualTo(1);
            _ = await Assert.That(options.Threads).IsNull();
        }
    }
}
