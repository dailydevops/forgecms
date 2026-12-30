namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed record LanguageModel(string Title) : ForgeModel
{
    public string? Language { get; init; }
}
