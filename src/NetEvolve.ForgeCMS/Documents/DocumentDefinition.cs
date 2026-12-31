namespace NetEvolve.ForgeCMS.Documents;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// A document without layout: a fixed address, a content type and the slot that renders it. Registered by the core
/// or, through a validated plugin registration, by a plugin; the address is never taken from a request.
/// </summary>
/// <param name="Address">The site-relative address, for example <c>/sitemap.xml</c>; see <c>ForgePluginRules.ValidateDocumentAddress</c>.</param>
/// <param name="ContentType">The content type from the closed list.</param>
/// <param name="Slot">The slot type; the template registry resolves its component like for every slot.</param>
/// <param name="CreateModel">Creates the model of the slot for one render.</param>
/// <param name="Plugin">The name of the plugin that registered the document, or <see langword="null"/> for the core and the host.</param>
internal sealed record DocumentDefinition(
    string Address,
    DocumentContentType ContentType,
    Type Slot,
    Func<IServiceProvider, CancellationToken, ValueTask<ForgeModel>> CreateModel,
    string? Plugin = null
);
