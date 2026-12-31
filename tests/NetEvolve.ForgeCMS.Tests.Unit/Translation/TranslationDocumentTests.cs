namespace NetEvolve.ForgeCMS.Tests.Unit.Translation;

using NetEvolve.ForgeCMS.Abstractions.Translation;

public class TranslationDocumentTests
{
    private const string Sample =
        "# Hello world\n\nSome *bold* text with `code()` and https://example.org/a?b=1 here.\n\n"
        + "```csharp\nvar hello = \"world\";\n```\n\n"
        + ":::note\nRemember {{ site.title }} and {% if x %}this{% endif %}.\n:::\n\n"
        + "- First item with [a link](https://example.org/x) inside\n- Second item\n\n"
        + "| Name | Value |\n|------|-------|\n| Cat | Dog |\n\n"
        + "[ref]: https://example.org/ref\n";

    private static readonly string[] Forbidden =
    [
        "var hello",
        "csharp",
        ":::",
        "note",
        "{{",
        "{%",
        "site.title",
        "https://",
        "code()",
        "`",
        "|--",
        "[ref]",
        "](",
    ];

    private static string Identity(string text) => text;

    private static TranslatedContent RoundTrip(TranslationDocument document, Func<string, string> map) =>
        document.Reassemble([.. document.Segments.Select(map)]);

    [Test]
    public async Task RoundTrip_WithIdentity_YieldsTheOriginal(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var document = TranslationDocument.Create(["A title", "A description"], Sample);

        var result = RoundTrip(document, Identity);

        _ = await Assert.That(result.Body).IsEqualTo(Sample);
        _ = await Assert.That(result.FrontMatterValues).IsEquivalentTo(["A title", "A description"]);
    }

    [Test]
    [Arguments("")]
    [Arguments("\n")]
    [Arguments("plain")]
    [Arguments("a\r\nb\r\n\r\nc  \r\n")]
    [Arguments("```\nunclosed fence\nstill code")]
    [Arguments("   leading spaces and trailing   ")]
    public async Task RoundTrip_WithOddInput_YieldsTheOriginal(string body, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = RoundTrip(TranslationDocument.Create([], body), Identity);

        _ = await Assert.That(result.Body).IsEqualTo(body);
    }

    [Test]
    public async Task Segments_NeverContainProtectedSyntax(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var document = TranslationDocument.Create(["Title with `code`"], Sample);

        var all = string.Join("\n", document.Segments);

        foreach (var forbidden in Forbidden)
        {
            _ = await Assert.That(all).DoesNotContain(forbidden);
        }
    }

    [Test]
    public async Task Segments_AreTheProseInDocumentOrder_FrontMatterFirst(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var document = TranslationDocument.Create(["Title"], "# Heading\n\nFirst paragraph.\n\nSecond one.");

        _ = await Assert
            .That(document.Segments)
            .IsEquivalentTo(["Title", "Heading", "First paragraph.", "Second one."]);
    }

    [Test]
    public async Task Reassemble_PutsTranslationsBackIntoTheStructure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var document = TranslationDocument.Create(
            ["Hello"],
            "# Hello\n\nSee `x` and [docs](https://example.org/d).\n\n```\ncode\n```\n\n:::tip\nGood.\n:::\n"
        );

        var result = RoundTrip(document, s => s.ToUpperInvariant());

        _ = await Assert.That(result.FrontMatterValues).IsEquivalentTo(["HELLO"]);
        _ = await Assert
            .That(result.Body)
            .IsEqualTo(
                "# HELLO\n\nSEE `x` AND [DOCS](https://example.org/d).\n\n```\ncode\n```\n\n:::tip\nGOOD.\n:::\n"
            );
    }

    [Test]
    public async Task Segments_SkipTextWithoutLetters(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var document = TranslationDocument.Create([" ", "2024"], "---\n\n* * *\n\n42\n");

        _ = await Assert.That(document.Segments).IsEmpty();
    }

    [Test]
    public async Task Segments_TrimWhitespace_AndKeepItInTheSkeleton(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var document = TranslationDocument.Create([], "  indented text  \n");

        _ = await Assert.That(document.Segments).IsEquivalentTo(["indented text"]);
        _ = await Assert.That(RoundTrip(document, _ => "X").Body).IsEqualTo("  X  \n");
    }

    [Test]
    public async Task FenceClosesOnlyWithTheSameMarker(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var document = TranslationDocument.Create(
            [],
            "~~~\n```\nstill code\n~~~\nProse.\n````\ncode\n```\nmore code\n````\n"
        );

        _ = await Assert.That(document.Segments).IsEquivalentTo(["Prose."]);
    }

    [Test]
    public async Task Reassemble_WithWrongSegmentCount_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var document = TranslationDocument.Create(["A"], "B");

        _ = await Assert.That(() => document.Reassemble(["only one"])).Throws<ArgumentException>();
    }

    [Test]
    public async Task Create_WithNull_Throws(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _ = await Assert.That(() => TranslationDocument.Create(null!, "b")).Throws<ArgumentNullException>();
        _ = await Assert.That(() => TranslationDocument.Create([], null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ProviderResult_SuccessAndFailure(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ok = TranslationResult.Success(["a"]);
        var failed = TranslationResult.Failure("quota");

        _ = await Assert.That(ok.Succeeded).IsTrue();
        _ = await Assert.That(failed.Succeeded).IsFalse();
        _ = await Assert.That(failed.FailureReason).IsEqualTo("quota");
        _ = await Assert.That(failed.Segments).IsEmpty();
        _ = await Assert.That(() => TranslationResult.Failure(" ")).Throws<ArgumentException>();
        _ = await Assert.That(() => TranslationResult.Success(null!)).Throws<ArgumentNullException>();
    }
}
