namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>A document a plugin registers: a fixed address without layout, rendered by a slot.</summary>
/// <param name="Address">The site-relative address, for example <c>/llms.txt</c>.</param>
/// <param name="ContentType">The content type.</param>
/// <param name="Slot">The slot type.</param>
/// <param name="Component">The default component of the slot.</param>
/// <param name="Model">The model type of the slot.</param>
/// <param name="CreateModel">Creates the model for one render.</param>
public sealed record ForgePluginDocument(
    string Address,
    ForgeDocumentContentType ContentType,
    Type Slot,
    Type Component,
    Type Model,
    Func<IServiceProvider, CancellationToken, ValueTask<ForgeModel>> CreateModel
);
