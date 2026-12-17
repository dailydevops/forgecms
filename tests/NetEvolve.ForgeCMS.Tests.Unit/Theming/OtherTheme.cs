namespace NetEvolve.ForgeCMS.Tests.Unit.Theming;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed class OtherTheme : IForgeTheme
{
    public ColorModes SupportedColorModes => ColorModes.Light;

    public void Configure(IForgeTemplateRegistry templates) => new TestTheme().Configure(templates);
}
