namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed record CalloutModel(string Title, string kind, RenderFragment Body) : ForgeModel;
