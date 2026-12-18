namespace NetEvolve.ForgeCMS.Tests.Unit.ExternalLinks;

using NetEvolve.ForgeCMS.ExternalLinks;

public class ExternalLinkCheckSettingsTests
{
    private static ExternalLinkCheckSettings Normalize(
        ExternalLinkCheckOptions options,
        List<string>? warnings = null
    ) => ExternalLinkCheckSettings.From(options, (name, _) => warnings?.Add(name));

    [Test]
    public async Task TheDefaults_AreTheDecidedOnes_AndTheCheckIsOff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var warnings = new List<string>();

        var settings = Normalize(new ExternalLinkCheckOptions(), warnings);

        _ = await Assert.That(settings.Enabled).IsFalse();
        _ = await Assert.That(settings.Interval).IsEqualTo(TimeSpan.FromHours(24));
        _ = await Assert.That(settings.RequestTimeout).IsEqualTo(TimeSpan.FromSeconds(10));
        _ = await Assert.That(settings.MaxConcurrency).IsEqualTo(4);
        _ = await Assert.That(settings.MinHostInterval).IsEqualTo(TimeSpan.FromSeconds(1));
        _ = await Assert.That(settings.MaxLinksPerRun).IsEqualTo(1000);
        _ = await Assert.That(settings.SuccessCacheDuration).IsEqualTo(TimeSpan.FromHours(24));
        _ = await Assert.That(settings.FailureCacheDuration).IsEqualTo(TimeSpan.FromHours(1));
        _ = await Assert.That(warnings).IsEmpty();
    }

    [Test]
    public async Task TheOptionsOfTheCore_HaveTheCheckSwitchedOff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(new ForgeCmsOptions().ExternalLinkCheck.Enabled).IsFalse();
    }

    [Test]
    public async Task ValuesBelowTheirRange_AreRaisedWithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var warnings = new List<string>();

        var settings = Normalize(
            new ExternalLinkCheckOptions
            {
                Interval = TimeSpan.FromMinutes(5),
                RequestTimeout = TimeSpan.Zero,
                MaxConcurrency = 0,
                MinHostInterval = TimeSpan.Zero,
                MaxLinksPerRun = -5,
                SuccessCacheDuration = TimeSpan.Zero,
                FailureCacheDuration = TimeSpan.FromSeconds(-1),
            },
            warnings
        );

        _ = await Assert.That(settings.Interval).IsEqualTo(TimeSpan.FromHours(1));
        _ = await Assert.That(settings.RequestTimeout).IsEqualTo(TimeSpan.FromSeconds(1));
        _ = await Assert.That(settings.MaxConcurrency).IsEqualTo(1);
        _ = await Assert.That(settings.MinHostInterval).IsEqualTo(TimeSpan.FromSeconds(0.25));
        _ = await Assert.That(settings.MaxLinksPerRun).IsEqualTo(1);
        _ = await Assert.That(settings.SuccessCacheDuration).IsEqualTo(TimeSpan.FromMinutes(1));
        _ = await Assert.That(settings.FailureCacheDuration).IsEqualTo(TimeSpan.FromMinutes(1));
        _ = await Assert.That(warnings.Count).IsEqualTo(7);
    }

    [Test]
    public async Task ValuesAboveTheirRange_AreLowered_WithAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var warnings = new List<string>();

        var settings = Normalize(
            new ExternalLinkCheckOptions
            {
                Interval = TimeSpan.FromDays(30),
                RequestTimeout = TimeSpan.FromMinutes(5),
                MaxConcurrency = 1000,
                MinHostInterval = TimeSpan.FromHours(1),
                MaxLinksPerRun = 1_000_000,
                SuccessCacheDuration = TimeSpan.FromDays(365),
                FailureCacheDuration = TimeSpan.FromDays(365),
            },
            warnings
        );

        _ = await Assert.That(settings.Interval).IsEqualTo(TimeSpan.FromDays(7));
        _ = await Assert.That(settings.RequestTimeout).IsEqualTo(TimeSpan.FromSeconds(60));
        _ = await Assert.That(settings.MaxConcurrency).IsEqualTo(16);
        _ = await Assert.That(settings.MinHostInterval).IsEqualTo(TimeSpan.FromSeconds(60));
        _ = await Assert.That(settings.MaxLinksPerRun).IsEqualTo(10_000);
        _ = await Assert.That(settings.SuccessCacheDuration).IsEqualTo(TimeSpan.FromDays(30));
        _ = await Assert.That(settings.FailureCacheDuration).IsEqualTo(TimeSpan.FromDays(30));
        _ = await Assert.That(warnings.Count).IsEqualTo(7);
    }

    [Test]
    public async Task ValuesOnTheBounds_AreKept_WithoutAWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var warnings = new List<string>();

        var settings = Normalize(
            new ExternalLinkCheckOptions
            {
                Interval = TimeSpan.FromHours(1),
                RequestTimeout = TimeSpan.FromSeconds(60),
                MaxConcurrency = 16,
                MinHostInterval = TimeSpan.FromSeconds(0.25),
                MaxLinksPerRun = 10_000,
            },
            warnings
        );

        _ = await Assert.That(settings.MaxConcurrency).IsEqualTo(16);
        _ = await Assert.That(warnings).IsEmpty();
    }
}
