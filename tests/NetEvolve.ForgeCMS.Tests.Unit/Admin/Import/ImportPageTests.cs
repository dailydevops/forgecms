namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Import;

using System.Globalization;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Admin.Import;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

public class ImportPageTests
{
    private sealed class German : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public German() => CultureInfo.CurrentUICulture = new CultureInfo("de");

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }

    private static IRenderedComponent<ImportPage> Render(ImportHost host) => host.Roles.Context.Render<ImportPage>();

    private static string RenderAt(ImportHost host, string path)
    {
        host.Roles.Context.Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return host.Roles.Context.Render<CascadingAuthenticationState>(p => p.AddChildContent<AdminRoutes>()).Markup;
    }

    private static async Task ChooseImporterAsync(IRenderedComponent<ImportPage> cut)
    {
        await cut.Find("#import-importer").ChangeAsync(new ChangeEventArgs { Value = "jekyll" });
        await cut.Find("form").SubmitAsync();
    }

    private static async Task PickAsync(IRenderedComponent<ImportPage> cut, string name, int size) =>
        await cut.InvokeAsync(() =>
            cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(new byte[size], name))
        );

    private static async Task UploadAsync(IRenderedComponent<ImportPage> cut, string name = "site.zip", int size = 3)
    {
        await PickAsync(cut, name, size);
        await cut.Find("form").SubmitAsync();
    }

    private static async Task ToOptionsAsync(IRenderedComponent<ImportPage> cut)
    {
        await ChooseImporterAsync(cut);
        await UploadAsync(cut);
    }

    private static async Task DryRunAsync(IRenderedComponent<ImportPage> cut, string? options = null)
    {
        await ToOptionsAsync(cut);
        if (options is not null)
        {
            await cut.Find("#import-options").ChangeAsync(new ChangeEventArgs { Value = options });
        }

        await cut.Find("form").SubmitAsync();
    }

    private static async Task RealRunAsync(IRenderedComponent<ImportPage> cut)
    {
        await cut.Find("#import-confirm").ChangeAsync(new ChangeEventArgs { Value = true });
        await cut.Find("#import-start").ClickAsync();
    }

    // ---- access ---------------------------------------------------------------------------------------------

    [Test]
    [Arguments(RoleHost.AuthorClaim)]
    [Arguments(RoleHost.EditorClaim)]
    [Arguments(RoleHost.ViewerClaim)]
    [Arguments(null)]
    public async Task OtherRoles_GetTheAnswerOfAnUnknownAddress_AndNoServiceCall(string? role)
    {
        using var known = new ImportHost(role);
        using var unknown = new ImportHost(role);

        var page = RenderAt(known, "/import");
        var missing = RenderAt(unknown, "/no-such-admin-page");

        _ = await Assert.That(page).IsEqualTo(missing);
        _ = await Assert.That(known.Service.Calls).IsEmpty();
        _ = await Assert.That(known.Audit.Entries).IsEmpty();
    }

    [Test]
    public async Task Admin_AtTheImportAddress_GetsThePage()
    {
        using var host = new ImportHost();

        var markup = RenderAt(host, "/import");

        _ = await Assert.That(markup).DoesNotContain("Page not found");
        _ = await Assert.That(markup).Contains("Import");
    }

    [Test]
    public async Task RoleLostDuringTheSession_DoesNotRun_AndWritesNoAudit()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await ToOptionsAsync(cut);

        host.Roles.State.Replace("author-1", RoleHost.AuthorClaim, raise: false);
        await cut.Find("form").SubmitAsync();

        _ = await Assert.That(host.Service.Calls).IsEmpty();
        _ = await Assert.That(cut.Markup).Contains("Page not found");
    }

    // ---- wizard ---------------------------------------------------------------------------------------------

    [Test]
    public async Task NoImporters_ShowsTheEmptyState()
    {
        using var host = new ImportHost();
        host.Service.Importers = [];

        var cut = Render(host);

        _ = await Assert.That(cut.Find("#import-empty").TextContent).Contains("No importers");
        _ = await Assert.That(cut.FindAll("form")).IsEmpty();
    }

    [Test]
    public async Task Steps_MarkTheCurrentOne_AndNextNeedsAChoice()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        _ = await Assert.That(cut.Find("[aria-current=step]").TextContent).Contains("Importer");

        await cut.Find("form").SubmitAsync();
        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("Choose an importer");

        await ChooseImporterAsync(cut);
        _ = await Assert.That(cut.Find("[aria-current=step]").TextContent).Contains("Source");
        await cut.Find("form").SubmitAsync();
        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("Choose a file");
        await cut.Find("#import-back-importer").ClickAsync();
        _ = await Assert.That(cut.FindAll("#import-importer")).HasSingleItem();
    }

    [Test]
    public async Task File_WithADisallowedExtension_IsRejected_AndNeverRead()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await ChooseImporterAsync(cut);

        await PickAsync(cut, "site.exe", 3);

        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("not accepted");
        _ = await Assert.That(cut.FindAll("#import-file-name")).IsEmpty();
    }

    [Test]
    public async Task File_Extension_IsCheckedCaseInsensitively_AndTheNameIsOnlyShown()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await ChooseImporterAsync(cut);

        await PickAsync(cut, "..\\..\\Site.ZIP", 3);

        _ = await Assert.That(cut.Find("#import-file-name").TextContent).Contains("Site.ZIP");
    }

    [Test]
    public async Task File_TooLarge_IsRejected()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await ChooseImporterAsync(cut);

        await PickAsync(cut, "site.zip", (int)ImportPage.MaxUploadBytes + 1);

        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("too large");
    }

    [Test]
    public async Task ConfiguredLimit_IsShown_AndEnforced(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new ImportHost();
        host.Service.MaxUploadBytes = 2 * 1024 * 1024;
        var cut = Render(host);
        await ChooseImporterAsync(cut);
        _ = await Assert.That(cut.Markup).Contains("Largest file: 2 MiB");

        await PickAsync(cut, "site.zip", (2 * 1024 * 1024) + 1);
        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("too large");

        await PickAsync(cut, "site.zip", 2 * 1024 * 1024);
        _ = await Assert.That(cut.FindAll("#import-file-name")).HasSingleItem();
    }

    [Test]
    [Arguments("en", "Import.Markdown", "Markdown site (Jekyll or Hugo)")]
    [Arguments("de", "Import.Markdown", "Markdown-Website (Jekyll oder Hugo)")]
    [Arguments("en", "Import.WordPress", "WordPress export")]
    [Arguments("de", "Import.WordPress", "WordPress-Export")]
    [Arguments("de", "Third party importer", "Third party importer")]
    public async Task ImporterName_IsLocalized_OrShownAsIs(
        string culture,
        string key,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            using var host = new ImportHost();
            host.Service.Importers = [new NamedImporter(key)];

            var cut = Render(host);

            _ = await Assert.That(cut.Find("option[value=named]").TextContent).IsEqualTo(expected);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private sealed class NamedImporter(string nameKey) : IContentImporter
    {
        public string Id => "named";

        public string NameKey => nameKey;

        public IReadOnlyCollection<string> Extensions => [".zip"];

        public ValueTask<ImportReport> ImportAsync(
            ImportRequest request,
            IProgress<ImportProgress>? progress,
            CancellationToken ct
        ) => throw new NotSupportedException();
    }

    [Test]
    public async Task DryRun_ShowsEveryItemAndProblem_WritesNoAudit_AndEncodesOutput()
    {
        using var host = new ImportHost();
        var cut = Render(host);

        await DryRunAsync(cut, "collection=blog\nmode = fast");

        var (id, length, name, options, dryRun) = host.Service.Calls.Single();
        _ = await Assert.That(dryRun).IsTrue();
        _ = await Assert.That(id).IsEqualTo("jekyll");
        _ = await Assert.That(length).IsEqualTo(3);
        _ = await Assert.That(name).IsEqualTo("site.zip");
        _ = await Assert.That(options["collection"]).IsEqualTo("blog");
        _ = await Assert.That(options["mode"]).IsEqualTo("fast");
        _ = await Assert.That(cut.FindAll("#import-items tbody tr").Count).IsEqualTo(3);
        _ = await Assert.That(cut.FindAll("#import-problems li").Count).IsEqualTo(3);
        _ = await Assert.That(cut.Markup).DoesNotContain("<script>");
        _ = await Assert.That(host.Audit.Entries).IsEmpty();
    }

    [Test]
    public async Task RealRun_NeedsTheConfirmation_AndWritesOneAuditEntry()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await DryRunAsync(cut);
        _ = await Assert.That(cut.Find("#import-start").HasAttribute("disabled")).IsTrue();

        await RealRunAsync(cut);

        _ = await Assert.That(host.Service.Calls.Select(c => c.DryRun).ToArray()).IsEquivalentTo([true, false]);
        var entry = host.Audit.Entries.Single();
        _ = await Assert.That(entry.Action).IsEqualTo(AuditAction.Migrated);
        _ = await Assert.That(entry.TargetType).IsEqualTo(AuditTargetType.Migration);
        _ = await Assert.That(entry.Source).IsEqualTo(AuditSource.Admin);
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert.That(entry.Target).Contains("import jekyll");
        _ = await Assert.That(entry.Target).DoesNotContain("site.zip");
        _ = await Assert.That(cut.Find("#import-report-title").TextContent).Contains("finished");
        _ = await Assert.That(cut.FindAll("#import-start")).IsEmpty();
    }

    [Test]
    public async Task ChangingTheOptions_DiscardsTheDryRun_SoNoRealRunIsOffered()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await DryRunAsync(cut);
        await cut.Find("#import-back-options").ClickAsync();

        await cut.Find("#import-options").ChangeAsync(new ChangeEventArgs { Value = "a=b" });

        _ = await Assert.That(cut.FindAll("#import-start")).IsEmpty();
        _ = await Assert.That(cut.FindAll("#import-report")).IsEmpty();
    }

    [Test]
    public async Task OptionsField_IsBounded_SoItStaysBelowTheCircuitMessageLimit()
    {
        using var host = new ImportHost();
        var cut = Render(host);

        await ToOptionsAsync(cut);

        var max = int.Parse(cut.Find("#import-options").GetAttribute("maxlength")!, CultureInfo.InvariantCulture);
        // The value travels twice per change, at worst 6 bytes per character as JSON; SignalR accepts 32 KB.
        _ = await Assert.That(max * 2 * 6).IsLessThan(32 * 1024);
        _ = await Assert
            .That(cut.Find("#import-options-hint").TextContent)
            .Contains(max.ToString(CultureInfo.InvariantCulture));
    }

    [Test]
    public async Task InvalidOptions_AreRefused_WithoutAServiceCall()
    {
        using var host = new ImportHost();
        var cut = Render(host);

        await DryRunAsync(cut, "no equals sign");

        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("not valid");
        _ = await Assert.That(host.Service.Calls).IsEmpty();
    }

    [Test]
    public async Task DuplicateOptionKeys_AreRefused()
    {
        using var host = new ImportHost();
        var cut = Render(host);

        await DryRunAsync(cut, "a=1\na=2");

        _ = await Assert.That(host.Service.Calls).IsEmpty();
    }

    [Test]
    public async Task Rejection_ShowsItsMessage()
    {
        using var host = new ImportHost();
        host.Service.Failure = new NetEvolve.ForgeCMS.Abstractions.Import.ImportRejectedException(
            NetEvolve.ForgeCMS.Abstractions.Import.ImportRejectionReason.InvalidOptions
        );
        var cut = Render(host);

        await DryRunAsync(cut);

        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("not valid");
        _ = await Assert.That(cut.FindAll("#import-report")).IsEmpty();
    }

    [Test]
    public async Task RunFailure_ShowsNoExceptionDetail()
    {
        using var host = new ImportHost();
        host.Service.Failure = new InvalidOperationException("Server=secret;Password=hunter2");
        var cut = Render(host);

        await DryRunAsync(cut);

        _ = await Assert.That(cut.Find("#import-error").TextContent).Contains("failed");
        _ = await Assert.That(cut.Markup).DoesNotContain("hunter2");
    }

    [Test]
    public async Task FailingAuditStore_IsShown_ButTheReportStays()
    {
        using var host = new ImportHost();
        host.Audit.Failure = new InvalidOperationException("audit down");
        var cut = Render(host);
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        _ = await Assert.That(cut.Find("#import-audit-error").TextContent).Contains("audit entry");
        _ = await Assert.That(cut.FindAll("#import-report")).HasSingleItem();
    }

    [Test]
    public async Task RealRun_Failure_WritesOneAuditEntryWithoutDetails()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        await DryRunAsync(cut);
        host.Service.Failure = new InvalidOperationException("Server=secret;Password=synthetic");

        await RealRunAsync(cut);

        var entry = host.Audit.Entries.Single();
        _ = await Assert.That(entry.Action).IsEqualTo(AuditAction.Migrated);
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert.That(entry.Target).IsEqualTo("import jekyll (failed)");
    }

    [Test]
    public async Task RealRun_Cancelled_ByLeavingThePage_WritesOneAuditEntry()
    {
        using var host = new ImportHost();
        var cut = Render(host);
        host.Service.Before = (dryRun, ct) =>
        {
            if (!dryRun)
            {
                cut.Instance.Dispose();
                ct.ThrowIfCancellationRequested();
            }
        };
        await DryRunAsync(cut);

        await RealRunAsync(cut);

        var entry = host.Audit.Entries.Single();
        _ = await Assert.That(entry.SubjectId).IsEqualTo("author-1");
        _ = await Assert.That(entry.Target).IsEqualTo("import jekyll (cancelled)");
    }

    [Test]
    public async Task LongReports_AreTruncatedInTheView()
    {
        using var host = new ImportHost();
        host.Service.Report = new(
            true,
            [
                .. Enumerable
                    .Range(0, 600)
                    .Select(i => new NetEvolve.ForgeCMS.Abstractions.Import.ImportItem(
                        $"docs/{i}.md",
                        NetEvolve.ForgeCMS.Abstractions.Import.ImportItemStatus.Created
                    )),
            ],
            [
                .. Enumerable
                    .Range(0, 250)
                    .Select(i => new NetEvolve.ForgeCMS.Abstractions.Import.ImportProblem(
                        NetEvolve.ForgeCMS.Abstractions.Import.ImportProblemSeverity.Info,
                        $"p{i}"
                    )),
            ]
        );
        var cut = Render(host);

        await DryRunAsync(cut);

        _ = await Assert.That(cut.FindAll("#import-items tbody tr").Count).IsEqualTo(500);
        _ = await Assert.That(cut.FindAll("#import-problems li").Count).IsEqualTo(200);
        _ = await Assert.That(cut.Markup).Contains("and 100 more items");
        _ = await Assert.That(cut.Markup).Contains("and 50 more problems");
    }

    // ---- rendering ------------------------------------------------------------------------------------------

    [Test]
    public async Task Form_MatchesSnapshot()
    {
        using var host = new ImportHost();

        var cut = Render(host);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task DryRunReport_MatchesSnapshot()
    {
        using var host = new ImportHost();
        var cut = Render(host);

        await DryRunAsync(cut);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }

    [Test]
    public async Task DryRunReport_German_MatchesSnapshot()
    {
        using var culture = new German();
        using var host = new ImportHost();
        var cut = Render(host);

        await DryRunAsync(cut);

        _ = await Verify(cut.Markup, "html").ScrubInlineGuids();
    }
}
