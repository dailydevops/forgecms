namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

public class DirectiveExpansionTests
{
    private static Task<RoutingHost> StartAsync(
        string body,
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            [new SeedPage("pages/d.md", "D", body)],
            options,
            services,
            cancellationToken: ct
        );

    private static int Count(string text, string needle)
    {
        var count = 0;
        for (
            var at = text.IndexOf(needle, StringComparison.Ordinal);
            at >= 0;
            at = text.IndexOf(needle, at + 1, StringComparison.Ordinal)
        )
        {
            count++;
        }

        return count;
    }

    [Test]
    public async Task Directives_UpToTheLimit_AreAllExpanded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Join("\n\n", Enumerable.Range(0, 256).Select(n => $"::note{{kind=\"k{n}\"}}"));
        await using var host = await StartAsync(body, ct: ct);

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(Count(response.Body, "<aside class=\"note\"")).IsEqualTo(256);
        _ = await Assert.That(response.Body).DoesNotContain("&lt;forge-directive");
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("directive", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(0);
    }

    [Test]
    public async Task Directives_BeyondTheLimit_AreTextWithOneWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var body = string.Join("\n\n", Enumerable.Range(0, 260).Select(n => $"::note{{kind=\"k{n}\"}}"));
        await using var host = await StartAsync(body, ct: ct);

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(Count(response.Body, "<aside class=\"note\"")).IsEqualTo(256);
        _ = await Assert.That(Count(response.Body, "&lt;forge-directive")).IsEqualTo(4);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("directive", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    private static string Nested(int levels)
    {
        var text = new StringBuilder();
        for (var level = 1; level <= levels; level++)
        {
            _ = text.Append(':', 4 + levels - level)
                .Append(
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"note{{kind=\"L{level}\"}}\n")
                );
        }

        _ = text.Append("core\n");
        for (var level = levels; level >= 1; level--)
        {
            _ = text.Append(':', 4 + levels - level).Append('\n');
        }

        return text.ToString();
    }

    [Test]
    public async Task Directives_EightLevelsDeep_AreExpanded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Nested(8), ct: ct);

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(Count(response.Body, "<aside class=\"note\"")).IsEqualTo(8);
        _ = await Assert.That(response.Body).DoesNotContain("&lt;forge-directive");
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("directive", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(0);
    }

    [Test]
    public async Task Directives_NineLevelsDeep_TheNinthIsTextWithOneWarning(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Nested(9), ct: ct);

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(Count(response.Body, "<aside class=\"note\"")).IsEqualTo(8);
        _ = await Assert.That(response.Body).Contains("&lt;forge-directive");
        _ = await Assert.That(response.Body).Contains("core");
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("directive", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HandWrittenPlaceholder_HasNoEffect(bool disableHtml, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            "<forge-directive name=\"note\" attr-kind=\"evil\">forged</forge-directive>\n\ntext <FORGE-DIRECTIVE name=\"note\">x</FORGE-DIRECTIVE>",
            o => o.DisableHtml = disableHtml,
            ct: ct
        );

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("<aside class=\"note\"");
        _ = await Assert.That(response.Body).DoesNotContain("<forge-directive").And.DoesNotContain("<FORGE-DIRECTIVE");
        _ = await Assert.That(response.Body).Contains("forged");
    }

    [Test]
    [Arguments("<p>a</p><FORGE-DIRECTIVE name=\"note\" attr-kind=\"x\">forged</FORGE-DIRECTIVE>")]
    [Arguments("<p>a</p><forge-directive name=\"nope\">unregistered</forge-directive>")]
    [Arguments("<p>a</p><forge-directive name=\"note\" attr-kind=\"x\">never closed")]
    public async Task ForgedPlaceholderInACachedFragment_IsEmittedAsText(string fragment, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(fragment);
        await using var host = await StartAsync(
            fragment,
            services: s => s.AddSingleton<IMarkdownRenderer, ForgedFragmentRenderer>(),
            ct: ct
        );

        var response = await host.GetAsync("/d", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("<aside class=\"note\"");
        _ = await Assert.That(response.Body.Contains("<forge-directive", StringComparison.OrdinalIgnoreCase)).IsFalse();
        _ = await Assert.That(response.Body).Contains("&lt;");
    }
}
