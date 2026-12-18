namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class ContentDraftCheckPublishAtTests
{
    private static Task<RoutingHost> StartAsync(CancellationToken ct) =>
        RoutingHost.StartAsync(StandardSite.Collections(), StandardSite.Pages(), cancellationToken: ct);

    [Test]
    [Arguments(null)]
    [Arguments("2027-03-01")]
    [Arguments("2027-03-01T09:30:00+02:00")]
    public async Task ValidOrMissingValue_YieldsNoEntry(string? value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var entries = await host
            .Services.GetRequiredService<IContentDraftCheck>()
            .CheckPublishAtAsync(new ContentPath("posts/new.md"), value, ct);

        _ = await Assert.That(entries).IsEmpty();
    }

    [Test]
    public async Task InvalidValue_YieldsAWarning_WithFileAndValue(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var entries = await host
            .Services.GetRequiredService<IContentDraftCheck>()
            .CheckPublishAtAsync(new ContentPath("posts/new.md"), "tomorrow\u0007", ct);

        var entry = entries.Single();
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.InvalidPublishAt);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("posts/new.md");
        _ = await Assert.That(entry.Message).Contains("tomorrow");
        _ = await Assert.That(entry.Message).DoesNotContain("\u0007");
        _ = await Assert.That(entry.Arguments.Values["file"]).IsEqualTo("posts/new.md");
        _ = await Assert.That(entry.Arguments.Values["value"]).Contains("tomorrow");
    }
}
