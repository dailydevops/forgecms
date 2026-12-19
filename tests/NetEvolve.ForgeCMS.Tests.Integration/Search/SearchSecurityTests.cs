namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Tests.Integration.StaticOnDemand;

public class SearchSecurityTests
{
    private const string Marker = "zqxjmarker";

    // Each value carries the marker word, so that a leak into a header, a log line or a stored file can be found.
    public static IEnumerable<(string Name, string Raw)> Hostile() =>
        [
            ("markup", $"<script>alert('{Marker}')</script>"),
            ("attribute", $"\"><img src=x onerror={Marker}>"),
            ("control", $"{Marker}\u0001\u0002\u001b[31m"),
            ("crlf", $"{Marker}\r\nSet-Cookie: x=1"),
            ("nul", $"{Marker}\0"),
            ("percent", $"{Marker}%00%0d%0a%"),
            ("invalid-utf8", $"{Marker}%ED%A0%80%FF"),
            ("many-words", string.Join(' ', Enumerable.Range(0, 60).Select(n => $"{Marker}{n}"))),
            ("long", Marker + new string('x', 5000)),
            ("homoglyph", $"{Marker}\uFF1Cscript\uFF1E"),
            ("rtl", $"{Marker}\u202Egpj.exe"),
        ];

    [Test]
    [MethodDataSource(nameof(Hostile))]
    public async Task HostileQuery_NeverReachesHtmlHeadersLogsOrStorage(string name, string raw, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = name;
        await using var host = await SearchHost.StartAsync(ct);
        var query = "q=" + Uri.EscapeDataString(raw);
        if (name == "invalid-utf8")
        {
            query = "q=" + Marker + "%ED%A0%80%FF";
        }

        var response = await host.GetAsync("/search", query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Body).DoesNotContain("<script");
        _ = await Assert.That(response.Body).DoesNotContain("<img");
        _ = await Assert.That(response.Body).DoesNotContain("onerror=");
        _ = await Assert.That(response.Body).DoesNotContain("\u0001");
        _ = await Assert.That(response.Body).DoesNotContain("\u202E");
        foreach (var header in response.Headers)
        {
            _ = await Assert
                .That(header.Value.ToString().Contains(Marker, StringComparison.OrdinalIgnoreCase))
                .IsFalse();
        }

        foreach (var entry in host.Parts.Logs.Entries)
        {
            _ = await Assert.That(entry.Message.Contains(Marker, StringComparison.OrdinalIgnoreCase)).IsFalse();
            _ = await Assert
                .That(
                    (entry.Exception?.ToString() ?? string.Empty).Contains(Marker, StringComparison.OrdinalIgnoreCase)
                )
                .IsFalse();
        }
    }

    [Test]
    public async Task EchoedQuery_IsEncoded_AndOnlyInNormalizedForm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync(
            "/search",
            "q=%3Cb%3Ebold%3C%2Fb%3E+%26+%22quoted%22",
            cancellationToken: ct
        );

        _ = await Assert.That(response.Body).Contains("<p class=\"q\">B BOLD QUOTED</p>");
        _ = await Assert.That(response.Body).Contains("value=\"B BOLD QUOTED\"");
        _ = await Assert.That(response.Body).DoesNotContain("<b>");
    }

    [Test]
    public async Task ARejectedQuery_IsNotEchoedAtAll(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=%3Cscript%3E%01" + Marker, cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain(Marker, StringComparison.OrdinalIgnoreCase);
        _ = await Assert.That(response.Body).Contains("value=\"\"");
    }

    [Test]
    public async Task NoRedirectIsBuiltFromInput(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync(
            "/search",
            "q=%0d%0aLocation:+https://evil.test&page=1%0d%0a",
            cancellationToken: ct
        );

        _ = await Assert.That(response.Header("Location")).IsEmpty();
        _ = await Assert.That(response.Status).IsNotEqualTo(301);
        var slash = await host.GetAsync("/search/", "q=needle", cancellationToken: ct);
        _ = await Assert.That(slash.Header("Location")).IsEmpty();
        _ = await Assert.That(slash.Status).IsEqualTo(404);
    }

    [Test]
    public async Task SearchRequests_CreateNoStoredFile_AndNoCacheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StaticHost.StartAsync(services: SearchHost.Register, cancellationToken: ct);

        _ = await host.GetAsync("/search?q=needle", cancellationToken: ct);
        _ = await host.GetAsync("/search?q=%01", cancellationToken: ct);
        _ = await host.GetAsync("/search?q=needle&page=999", cancellationToken: ct);
        _ = await host.GetAsync("/search?q=" + Marker, cancellationToken: ct);

        _ = await Assert
            .That(host.StoredFiles.Where(f => f.Contains("search", StringComparison.OrdinalIgnoreCase)))
            .IsEmpty();
        _ = await Assert
            .That(host.StoredFiles.Any(f => f.Contains(Marker, StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
        var counter = host.Parts.Counter;
        var before = counter.Renders;
        _ = await host.GetAsync("/search?q=" + Marker, cancellationToken: ct);
        _ = await Assert.That(counter.Renders).IsEqualTo(before + 1);
    }
}
