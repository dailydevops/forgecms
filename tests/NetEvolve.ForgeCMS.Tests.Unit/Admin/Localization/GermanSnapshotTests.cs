namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Localization;

using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Admin.Diagnostics;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

public class GermanSnapshotTests
{
    private sealed class FakeDiagnostics : IContentDiagnostics
    {
        public int DroppedCount => 3;

        public IReadOnlyList<ContentDiagnosticEntry> GetEntries(string? sourcePath = null) =>
            [
                new(ContentDiagnosticSeverity.Warning, "BrokenInternalLink", "blog/a.md", 3, 7, "Synthetic message"),
                new(ContentDiagnosticSeverity.Error, "InvalidPermalink", "blog/b.md", null, null, "Another message"),
            ];
    }

    private sealed class German : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public German() => CultureInfo.CurrentUICulture = new CultureInfo("de");

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    [Test]
    public async Task AdminHome_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var context = new BunitContext();
        _ = context.Services.AddLocalization();

        var cut = context.Render<AdminHome>();

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task DiagnosticsPage_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new ContentTestHost();
        _ = host.Context.Services.AddSingleton<IContentDiagnostics>(new FakeDiagnostics());

        var cut = host.Context.Render<DiagnosticsPage>();

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task ContentListPage_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new ContentTestHost();
        _ = await host.SeedAsync("a", "Alpha", draft: true);
        _ = await host.SeedAsync("b", "Bravo");

        var cut = host.Context.Render<ContentListPage>(p => p.Add(c => c.Collection, "blog"));

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task ContentEditPage_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new ContentTestHost();

        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task AssetsPage_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new Assets.AssetHost(Roles.RoleHost.EditorClaim);
        _ = await host.Roles.Assets.SaveAsync(
            new AssetPath("media/logo.png"),
            new MemoryStream(Assets.AssetHost.Png),
            "image/png",
            null,
            default
        );

        var cut = host.Roles.Context.Render<AssetsPage>();

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }
}
