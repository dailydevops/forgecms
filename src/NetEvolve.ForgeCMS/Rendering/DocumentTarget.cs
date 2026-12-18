namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Documents;

/// <summary>A document without layout. Created only from a registered document, never from a request value.</summary>
/// <param name="Document">The registered document.</param>
internal sealed record DocumentTarget(DocumentDefinition Document) : RenderTarget;
