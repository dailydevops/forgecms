namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown.Directives;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Templates;

public sealed record TwoFragmentsModel(RenderFragment A, RenderFragment B) : ForgeModel;
