namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Translation;

using NetEvolve.ForgeCMS.Abstractions.Translation;

/// <summary>A provider the container creates; tests only.</summary>
public sealed class RegisteredProviderA : ITranslationProvider
{
    public string Name => "A";

    public ValueTask<TranslationResult> TranslateAsync(
        IReadOnlyList<string> segments,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return ValueTask.FromResult(TranslationResult.Success(segments));
    }
}
