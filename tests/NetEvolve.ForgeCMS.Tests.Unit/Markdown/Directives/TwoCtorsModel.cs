namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed record TwoCtorsModel : ForgeModel
{
    public TwoCtorsModel() { }

    public TwoCtorsModel(string a) => A = a;

    public string A { get; } = string.Empty;
}
