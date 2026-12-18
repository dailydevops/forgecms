namespace NetEvolve.ForgeCMS.Tests.Integration.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Contracts.Diagnostics;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The named values of the core's own codes: links, directives and slots (WP-131b).</summary>
public class StructuredRenderDiagnosticsTests
{
    private static string? Violation(ContentDiagnosticEntry entry)
    {
        var values = entry.Arguments.Values;
        _ = values.TryGetValue("kind", out var kind);
        var row = DiagnosticsDocTable.Rows().SingleOrDefault(r => r.Code == entry.Code && r.Kind == kind);
        if (row is null)
        {
            return $"{entry.Code}/{kind}: no documented row";
        }

        var missing = row.Arguments.Except(values.Keys).ToArray();
        var extra = values.Keys.Except(row.Arguments).Except(["kind"]).ToArray();
        return missing.Length + extra.Length == 0
            ? null
            : $"{entry.Code}/{kind}: {string.Join(',', missing)} {string.Join(',', extra)}";
    }

    private static Task<RoutingHost> StartAsync(
        string body,
        IReadOnlyDictionary<string, object?>? frontMatter = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage("pages/d.md", "D", body, frontMatter), new SeedPage("pages/pic.png", "pic")],
            cancellationToken: ct
        );

    private static IReadOnlyList<ContentDiagnosticEntry> Entries(RoutingHost host) =>
        host.Services.GetRequiredService<IContentDiagnostics>().GetEntries("pages/d.md");

    [Test]
    public async Task BrokenLinks_CarryKindReasonTargetAndLine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            "First.\n\n[page](/nowhere)\n\n![img](/media/none.png)\n\n[bad](//x)",
            ct: ct
        );

        await host.Services.GetRequiredService<ContentLinkChecker>().RunAsync(ct);

        var entries = Entries(host);
        _ = await Assert.That(entries.Select(Violation).Where(v => v is not null)).IsEmpty();
        var page = entries.Single(e =>
            e.Code == ContentDiagnosticCodes.BrokenInternalLink && e.Arguments.Values["target"] == "/nowhere"
        );
        _ = await Assert.That(page.Arguments.Values["kind"]).IsEqualTo("link");
        _ = await Assert.That(page.Arguments.Values["reason"]).IsEqualTo("noPage");
        _ = await Assert.That(page.Arguments.Values["line"]).IsEqualTo("3");
        var image = entries.Single(e => e.Code == ContentDiagnosticCodes.BrokenAssetReference);
        _ = await Assert.That(image.Arguments.Values["kind"]).IsEqualTo("image");
        _ = await Assert.That(image.Arguments.Values["reason"]).IsEqualTo("noAsset");
    }

    [Test]
    public async Task RenderWarnings_CarryTheirValues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body =
            "::bogus\n\n" + string.Join("\n\n", Enumerable.Range(0, 260).Select(n => $"::note{{kind=\"k{n}\"}}"));
        await using var host = await StartAsync(body, new Dictionary<string, object?> { ["slot"] = "Nope<b>" }, ct);

        _ = await host.GetAsync("/d", cancellationToken: ct);

        var entries = Entries(host);
        _ = await Assert.That(entries.Select(Violation).Where(v => v is not null)).IsEmpty();
        _ = await Assert
            .That(entries.Single(e => e.Code == ContentDiagnosticCodes.UnknownDirective).Arguments.Values["name"])
            .IsEqualTo("bogus");
        var slot = entries.Single(e => e.Code == ContentDiagnosticCodes.UnknownSlot);
        _ = await Assert.That(slot.Arguments.Values["kind"]).IsEqualTo("page");
        _ = await Assert.That(slot.Arguments.Values["slot"]).IsEqualTo("Nope<b>");
        var limit = entries.Single(e => e.Code == ContentDiagnosticCodes.DirectiveLimit);
        _ = await Assert.That(limit.Arguments.Values["maxDirectives"]).IsEqualTo("256");
    }
}
