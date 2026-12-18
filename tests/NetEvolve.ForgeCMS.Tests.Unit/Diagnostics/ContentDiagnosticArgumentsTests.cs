namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;

public class ContentDiagnosticArgumentsTests
{
    [Test]
    public async Task Empty_HasNoValues_AndIsTheDefaultOfAnEntry()
    {
        var entry = new ContentDiagnosticEntry(ContentDiagnosticSeverity.Warning, "X", "p", null, null, "m");

        _ = await Assert.That(ContentDiagnosticArguments.Empty.Values).IsEmpty();
        _ = await Assert.That(entry.Arguments).IsEqualTo(ContentDiagnosticArguments.Empty);
    }

    [Test]
    public async Task Of_KeepsNamesAndValues()
    {
        var arguments = ContentDiagnosticArguments.Of(("file", "a.md"), ("line", "3"));

        _ = await Assert.That(arguments.Values["file"]).IsEqualTo("a.md");
        _ = await Assert.That(arguments.Values["line"]).IsEqualTo("3");
    }

    [Test]
    public async Task Create_KeepsAtMostSixArguments()
    {
        var arguments = ContentDiagnosticArguments.Create(
            Enumerable.Range(0, 20).Select(i => KeyValuePair.Create("k" + i, "v"))
        );

        _ = await Assert.That(arguments.Values.Count).IsEqualTo(6);
    }

    [Test]
    [Arguments("")]
    [Arguments("1bad")]
    [Arguments("has space")]
    [Arguments("a-b")]
    [Arguments("a\u202Eb")]
    [Arguments("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task Create_LeavesOutAnInvalidName(string name)
    {
        var arguments = ContentDiagnosticArguments.Of((name, "v"), ("ok", "v"));

        _ = await Assert.That(arguments.Values.Keys).IsEquivalentTo(["ok"]);
    }

    [Test]
    public async Task Create_AcceptsANameOfThirtyTwoCharacters()
    {
        var name = new string('a', 32);

        _ = await Assert.That(ContentDiagnosticArguments.Of((name, "v")).Values.ContainsKey(name)).IsTrue();
    }

    [Test]
    public async Task Create_CutsAValueAtTwoHundredCharacters_AndReplacesControlAndBidirectionalCharacters()
    {
        var arguments = ContentDiagnosticArguments.Of(("target", "a\u202Eb\nc\u0000" + new string('x', 400)));

        var value = arguments.Values["target"];

        _ = await Assert.That(value.Length).IsEqualTo(ContentDiagnosticArguments.MaxValueLength);
        _ = await Assert.That(value).StartsWith("a?b?c?x");
        _ = await Assert.That(value).EndsWith("...");
        _ = await Assert.That(value.Any(c => c is '\u202E' or '\n' or '\0')).IsFalse();
    }

    [Test]
    public async Task Create_NullAndNullValues_AreHandled()
    {
        _ = await Assert.That(ContentDiagnosticArguments.Create(null)).IsEqualTo(ContentDiagnosticArguments.Empty);
        _ = await Assert.That(ContentDiagnosticArguments.Of(("a", null!)).Values["a"]).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TwoInstancesWithTheSameValues_AreEqual_AndHaveTheSameHash()
    {
        var a = ContentDiagnosticArguments.Of(("a", "1"), ("b", "2"));
        var b = ContentDiagnosticArguments.Of(("b", "2"), ("a", "1"));

        _ = await Assert.That(a).IsEqualTo(b);
        _ = await Assert.That(a.GetHashCode()).IsEqualTo(b.GetHashCode());
        _ = await Assert.That(a.Equals((object)b)).IsTrue();
        _ = await Assert.That(a).IsNotEqualTo(ContentDiagnosticArguments.Of(("a", "1")));
        _ = await Assert.That(a).IsNotEqualTo(ContentDiagnosticArguments.Of(("a", "1"), ("b", "3")));
        _ = await Assert.That(a.Equals(null)).IsFalse();
    }

    [Test]
    public async Task Entries_WithTheSameArguments_AreEqual_AndNullIsTreatedAsEmpty()
    {
        var one = new ContentDiagnosticEntry(ContentDiagnosticSeverity.Warning, "X", "p", null, null, "m")
        {
            Arguments = ContentDiagnosticArguments.Of(("a", "1")),
        };
        var two = new ContentDiagnosticEntry(ContentDiagnosticSeverity.Warning, "X", "p", null, null, "m")
        {
            Arguments = ContentDiagnosticArguments.Of(("a", "1")),
        };
        var none = one with { Arguments = null! };

        _ = await Assert.That(one).IsEqualTo(two);
        _ = await Assert.That(none.Arguments).IsEqualTo(ContentDiagnosticArguments.Empty);
    }

    [Test]
    public async Task Collector_KeepsTheArguments_AndTheirBounds()
    {
        var collector = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        var entry = new ContentDiagnosticEntry(
            ContentDiagnosticSeverity.Warning,
            "InvalidPath",
            "x.md",
            null,
            null,
            "m"
        )
        {
            Arguments = ContentDiagnosticArguments.Of(("file", "x.md"), ("detail", new string('d', 900))),
        };

        collector.ReplaceForSource("a", "x.md", [entry]);

        var stored = collector.GetEntries("x.md").Single();
        _ = await Assert.That(stored.Arguments.Values["file"]).IsEqualTo("x.md");
        _ = await Assert.That(stored.Arguments.Values["detail"].Length).IsEqualTo(200);
    }
}
