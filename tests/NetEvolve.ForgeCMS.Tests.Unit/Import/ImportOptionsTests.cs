namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class ImportOptionsTests
{
    private static ValidateOptionsResult Validate(long maxUploadBytes)
    {
        var o = new ForgeCmsOptions();
        o.Import.MaxUploadBytes = maxUploadBytes;
        return new ImportOptionsValidator().Validate(null, o);
    }

    [Test]
    public async Task Default_IsTwentyMebibytes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(new ForgeCmsOptions().Import.MaxUploadBytes).IsEqualTo(20L * 1024 * 1024);
    }

    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    [Arguments(ImportOptions.MaxUploadBytesLimit + 1)]
    [Arguments(long.MaxValue)]
    public async Task OutOfBounds_Fails(long value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(Validate(value).Failed).IsTrue();
    }

    [Test]
    [Arguments(1L)]
    [Arguments(ImportOptions.MaxUploadBytesLimit)]
    public async Task AtBounds_Succeeds(long value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert.That(Validate(value).Succeeded).IsTrue();
    }

    [Test]
    public async Task AddForgeCms_BadImportOptions_FailOnStartValidation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services.AddLogging().AddForgeCms(o => o.Import.MaxUploadBytes = 0).UseTempAuditDirectory();
        using var provider = services.BuildServiceProvider();

        _ = await Assert
            .That(() => provider.GetRequiredService<IOptions<ForgeCmsOptions>>().Value)
            .Throws<OptionsValidationException>();
    }

    [Test]
    public async Task Service_ReportsTheConfiguredLimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services.AddLogging().AddSingleton<IContentStore>(new InMemoryContentStore());
        _ = services.AddForgeCms(o => o.Import.MaxUploadBytes = 64L * 1024 * 1024).UseTempAuditDirectory();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var service = scope.ServiceProvider.GetRequiredService<IImportService>();

        _ = await Assert.That(service.MaxUploadBytes).IsEqualTo(64L * 1024 * 1024);
    }
}
