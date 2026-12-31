namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Plugins;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>Documents a plugin registers with <c>AddDocument</c>, on a real host.</summary>
public class PluginDocumentTests
{
    private static Task<RoutingHost> StartAsync<TPlugin>(
        TestDocumentState? state = null,
        IReadOnlyList<SeedPage>? pages = null,
        DocumentDefinition[]? core = null,
        Action<IServiceCollection>? more = null,
        CancellationToken ct = default
    )
        where TPlugin : class, IForgePlugin, new() =>
        DocumentHost.StartAsync(
            pages ?? StandardSite.Pages(),
            state ?? new TestDocumentState(),
            core ?? [],
            services: s =>
            {
                _ = new PluginTestBuilder(s).AddForgeCmsPlugin<TPlugin>();
                more?.Invoke(s);
            },
            ct: ct
        );

    [Test]
    public async Task Get_ServesTheDocument_WithTheContentTypeOfTheRegistration(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<LlmsPlugin>(ct: ct);

        var response = await host.GetAsync("/llms.txt", cancellationToken: ct);
        var second = await host.GetAsync("/llms-full.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/plain; charset=utf-8");
        _ = await Assert.That(response.Body).IsEqualTo("User-agent: *\nfirst");
        _ = await Assert.That(second.Status).IsEqualTo(200);
    }

    [Test]
    public async Task Head_AnswersTheLengthWithoutBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<LlmsPlugin>(ct: ct);

        var response = await host.SendAsync("HEAD", "/llms.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).IsEmpty();
        _ = await Assert.That(response.Header("Content-Length")).IsEqualTo("19");
    }

    [Test]
    [Arguments("POST")]
    [Arguments("DELETE")]
    public async Task OtherMethods_Answer405(string method, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<LlmsPlugin>(ct: ct);

        var response = await host.SendAsync(method, "/llms.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(405);
    }

    [Test]
    public async Task IfNoneMatch_Answers304(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<LlmsPlugin>(ct: ct);

        var first = await host.GetAsync("/llms.txt", cancellationToken: ct);
        var second = await host.GetAsync(
            "/llms.txt",
            headers: h => h["If-None-Match"] = first.Header("ETag"),
            cancellationToken: ct
        );

        _ = await Assert.That(second.Status).IsEqualTo(304);
    }

    [Test]
    public async Task QueryString_CreatesNoCacheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<LlmsPlugin>(ct: ct);

        _ = await host.GetAsync("/llms.txt", cancellationToken: ct);
        _ = await host.GetAsync("/llms.txt", "a=1", cancellationToken: ct);
        _ = await host.GetAsync("/llms.txt", "a=2", cancellationToken: ct);

        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task ContentAtTheAddress_Wins_WithOneWarningNamingThePlugin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<LlmsPlugin>(
            pages: [new SeedPage("pages/llms.md", "Llms", "page body", StandardSite.Meta(("permalink", "/llms.txt")))],
            ct: ct
        );

        var first = await host.GetAsync("/llms.txt", cancellationToken: ct);
        _ = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(first.Body).Contains("page body");
        var warning = host
            .Parts.Logs.Entries.Where(e =>
                e.Level == LogLevel.Warning && e.Message.Contains("hides the document", StringComparison.Ordinal)
            )
            .Select(e => e.Message)
            .Single();
        _ = await Assert.That(warning).Contains("'llms'");
        _ = await Assert.That(warning).Contains("/llms.txt");
    }

    [Test]
    public async Task ContentChange_InvalidatesTheDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState();
        await using var host = await StartAsync<LlmsPlugin>(state, ct: ct);
        _ = await host.GetAsync("/llms.txt", cancellationToken: ct);
        state.Text = "second";
        var item = host.Parts.Items.Single(i => i.Path.Value == "pages/about.md");

        await host.PublishAsync(
            new ContentChanged
            {
                ContentId = item.Id,
                Path = item.Path,
                Kind = ChangeKind.Updated,
                Version = item.Version,
            },
            ct
        );
        var after = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(after.Body).Contains("second");
    }

    [Test]
    public async Task ReplaceTemplate_ChangesTheLookOfThePluginDocument(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync<XmlDocumentPlugin>(
            more: s =>
                _ = s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<TestXmlSlot, ReplacedXmlComponent>())
                ),
            ct: ct
        );

        var response = await host.GetAsync("/plugin.xml", cancellationToken: ct);

        _ = await Assert.That(response.Body).IsEqualTo("<replaced>first</replaced>");
    }

    [Test]
    public async Task RenderError_Answers500_IsNotCached_AndRecovers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState { Fail = true };
        await using var host = await StartAsync<LlmsPlugin>(state, ct: ct);

        var failed = await host.GetAsync("/llms.txt", cancellationToken: ct);
        state.Fail = false;
        var recovered = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(failed.Status).IsEqualTo(500);
        _ = await Assert.That(failed.Header("Cache-Control")).Contains("no-store");
        _ = await Assert.That(recovered.Status).IsEqualTo(200);
    }

    [Test]
    public async Task OutputOverSixteenMiB_Answers500_AndLogsAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = new TestDocumentState { Text = new string('a', (16 * 1024 * 1024) + 1) };
        await using var host = await StartAsync<LlmsPlugin>(state, ct: ct);

        var response = await host.GetAsync("/llms.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Any(e =>
                    e.Level == LogLevel.Error && e.Message.Contains("/llms.txt", StringComparison.Ordinal)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task CollisionWithACoreDocument_StopsTheStart_NamingThePlugin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var host = await StartAsync<LlmsPlugin>(core: [DocumentHost.Text("/llms.txt")], ct: ct);
        });

        _ = await Assert.That(exception!.Message).Contains("'/llms.txt'").And.Contains("'llms'");
    }

    [Test]
    public async Task AddressOnAReservedPrefix_StopsTheStart_NamingThePlugin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(async () =>
        {
            await using var host = await StartAsync<ReservedDocumentPlugin>(ct: ct);
        });

        _ = await Assert.That(exception!.Message).Contains("reserved prefix").And.Contains("'reserved'");
    }

    [Test]
    public async Task Export_IncludesThePluginDocument_AndSkipsItWhenContentHoldsTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var plain = await ExportHost.StartStandardAsync(
            configureServices: (s, p) =>
            {
                DocumentHost.Register(s, new TestDocumentState());
                _ = new PluginTestBuilder(s).AddForgeCmsPlugin<LlmsPlugin>();
            },
            cancellationToken: ct
        );
        await using var hidden = await ExportHost.StartStandardAsync(
            pages:
            [
                .. StandardSite.Pages(),
                new SeedPage("pages/llms.md", "Llms", "page body", StandardSite.Meta(("permalink", "/llms.txt"))),
            ],
            configureServices: (s, p) =>
            {
                DocumentHost.Register(s, new TestDocumentState());
                _ = new PluginTestBuilder(s).AddForgeCmsPlugin<LlmsPlugin>();
            },
            cancellationToken: ct
        );

        var included = await plain.ExportAsync(cancellationToken: ct);
        var skipped = await hidden.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(included.Failed).IsEmpty();
        _ = await Assert.That(included.Exported).Contains("/llms.txt").And.Contains("/llms-full.txt");
        _ = await Assert
            .That(await File.ReadAllTextAsync(Path.Combine(plain.Output, "llms.txt"), ct))
            .IsEqualTo("User-agent: *\nfirst");
        _ = await Assert.That(skipped.Skipped).Contains("/llms.txt");
    }
}
