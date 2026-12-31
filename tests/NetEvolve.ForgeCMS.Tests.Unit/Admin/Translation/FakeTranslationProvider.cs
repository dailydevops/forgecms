namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>A provider double that records every call; tests only.</summary>
internal sealed class FakeTranslationProvider(string name = "Fake Translator") : ITranslationProvider
{
    public string Name { get; } = name;

    public List<(IReadOnlyList<string> Segments, string From, string To)> Calls { get; } = [];

    public Func<IReadOnlyList<string>, TranslationResult>? Behavior { get; set; }

    public ValueTask<TranslationResult> TranslateAsync(
        IReadOnlyList<string> segments,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Calls.Add((segments, sourceLanguage, targetLanguage));
        return ValueTask.FromResult(
            Behavior?.Invoke(segments)
                ?? TranslationResult.Success([.. segments.Select(s => "[" + targetLanguage + "] " + s)])
        );
    }
}
