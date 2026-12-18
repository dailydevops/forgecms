namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>Slot of an Atom-like test document that uses an element HTML treats as void.</summary>
public abstract class TestAtomSlot : ForgeTemplate<TestDocumentModel>;
