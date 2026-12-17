namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

public class ContentDiagnosticTextTests
{
    [Test]
    public async Task Clean_Null_IsEmpty() =>
        await Assert.That(ContentDiagnosticText.Clean(null)).IsEqualTo(string.Empty);

    [Test]
    [Arguments("line1\r\nline2", "line1??line2")]
    [Arguments("esc\u001b[31mred", "esc?[31mred")]
    [Arguments("sep\u2028para\u2029end", "sep?para?end")]
    [Arguments("a\u202eb\u2066c\u200ed", "a?b?c?d")]
    [Arguments("tab\there\0nul", "tab?here?nul")]
    public async Task Clean_ReplacesControlSeparatorAndBidiCharacters(string input, string expected) =>
        await Assert.That(ContentDiagnosticText.Clean(input)).IsEqualTo(expected);

    [Test]
    public async Task Clean_KeepsOrdinaryTextAndSurrogatePairs()
    {
        const string Text = "Grüße 日本語 \U0001F600 ok";

        _ = await Assert.That(ContentDiagnosticText.Clean(Text)).IsEqualTo(Text);
    }

    [Test]
    public async Task Clean_ReplacesLoneSurrogates() =>
        await Assert.That(ContentDiagnosticText.Clean("a\ud800b")).IsEqualTo("a?b");

    [Test]
    public async Task Clean_LongText_IsCutAtTheLimit()
    {
        var cleaned = ContentDiagnosticText.Clean(new string('x', 10_000));

        _ = await Assert.That(cleaned.Length).IsEqualTo(ContentDiagnosticText.MaxLength);
        _ = await Assert.That(cleaned).EndsWith("...");
    }

    [Test]
    public async Task Clean_CutInsideASurrogatePair_DoesNotLeaveAHalf()
    {
        var text = new string('x', ContentDiagnosticText.MaxLength - 4) + "\U0001F600\U0001F600";

        var cleaned = ContentDiagnosticText.Clean(text);

        _ = await Assert.That(cleaned.Length).IsLessThanOrEqualTo(ContentDiagnosticText.MaxLength);
        _ = await Assert.That(cleaned.Contains('?', StringComparison.Ordinal)).IsFalse();
    }
}
