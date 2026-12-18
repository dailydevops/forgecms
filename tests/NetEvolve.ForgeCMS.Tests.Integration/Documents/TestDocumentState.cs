namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>The text the test documents show; a test changes it to prove a re-render.</summary>
public sealed class TestDocumentState
{
    /// <summary>Gets or sets the text.</summary>
    public string Text { get; set; } = "first";

    /// <summary>Gets or sets a value indicating whether the model factory fails.</summary>
    public bool Fail { get; set; }
}
