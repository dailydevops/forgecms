namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public sealed class CommentsTheme : IForgeTheme
{
    public ColorModes SupportedColorModes => ColorModes.Light;

    public void Configure(IForgeTemplateRegistry templates)
    {
        ArgumentNullException.ThrowIfNull(templates);
        _ = templates.Use<Comments, ThemeComments>();
    }
}
