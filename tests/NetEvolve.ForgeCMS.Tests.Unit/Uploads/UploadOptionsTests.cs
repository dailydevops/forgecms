namespace NetEvolve.ForgeCMS.Tests.Unit.Uploads;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Uploads;

public class UploadOptionsTests
{
    private static ValidateOptionsResult Validate(Action<UploadOptions> configure)
    {
        var o = new ForgeCmsOptions();
        configure(o.Uploads);
        return new UploadOptionsValidator().Validate(null, o);
    }

    [Test]
    public async Task Defaults_AreTenMegabytesAndThirtySeconds()
    {
        var o = new ForgeCmsOptions().Uploads;

        _ = await Assert.That(o.MaxBytes).IsEqualTo(10L * 1024 * 1024);
        _ = await Assert.That(o.ScannerTimeout).IsEqualTo(TimeSpan.FromSeconds(30));
        _ = await Assert.That(new UploadOptionsValidator().Validate(null, new ForgeCmsOptions()).Succeeded).IsTrue();
    }

    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    [Arguments(UploadOptions.MaxBytesLimit + 1)]
    [Arguments(long.MaxValue)]
    public async Task MaxBytes_OutOfBounds_Fails(long value) =>
        _ = await Assert.That(Validate(o => o.MaxBytes = value).Failed).IsTrue();

    [Test]
    [Arguments(1L)]
    [Arguments(UploadOptions.MaxBytesLimit)]
    public async Task MaxBytes_AtBounds_Succeeds(long value) =>
        _ = await Assert.That(Validate(o => o.MaxBytes = value).Succeeded).IsTrue();

    [Test]
    public async Task ScannerTimeout_OutOfBounds_Fails()
    {
        _ = await Assert.That(Validate(o => o.ScannerTimeout = TimeSpan.Zero).Failed).IsTrue();
        _ = await Assert.That(Validate(o => o.ScannerTimeout = TimeSpan.FromSeconds(-1)).Failed).IsTrue();
        _ = await Assert
            .That(Validate(o => o.ScannerTimeout = UploadOptions.ScannerTimeoutLimit + TimeSpan.FromTicks(1)).Failed)
            .IsTrue();
        _ = await Assert.That(Validate(o => o.ScannerTimeout = Timeout.InfiniteTimeSpan).Failed).IsTrue();
    }

    [Test]
    public async Task ScannerTimeout_AtBounds_Succeeds()
    {
        _ = await Assert.That(Validate(o => o.ScannerTimeout = TimeSpan.FromTicks(1)).Succeeded).IsTrue();
        _ = await Assert.That(Validate(o => o.ScannerTimeout = UploadOptions.ScannerTimeoutLimit).Succeeded).IsTrue();
    }

    [Test]
    public async Task AddForgeCms_BadUploadOptions_FailOnStartValidation()
    {
        var services = new ServiceCollection();
        _ = services.AddLogging().AddForgeCms(o => o.Uploads.MaxBytes = 0).UseTempAuditDirectory();
        using var provider = services.BuildServiceProvider();

        _ = await Assert
            .That(() => provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value)
            .Throws<OptionsValidationException>();
    }

    [Test]
    public async Task AddForgeCms_RegistersUploadLimitsFromTheOptions()
    {
        var services = new ServiceCollection();
        _ = services.AddLogging().AddForgeCms(o => o.Uploads.MaxBytes = 12345).UseTempAuditDirectory();
        using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IUploadLimits>().MaxBytes).IsEqualTo(12345L);
    }
}
