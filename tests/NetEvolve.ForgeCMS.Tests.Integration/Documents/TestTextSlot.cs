namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>Slot of a plain text test document.</summary>
public abstract class TestTextSlot : ForgeTemplate<TestDocumentModel>;
