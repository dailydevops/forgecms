namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>The model of the test documents.</summary>
/// <param name="Text">The text to show.</param>
public sealed record TestDocumentModel(string Text) : ForgeModel;
