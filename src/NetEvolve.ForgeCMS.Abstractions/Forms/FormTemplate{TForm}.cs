namespace NetEvolve.ForgeCMS.Abstractions.Forms;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Slot that renders the form of type <typeparamref name="TForm"/>. A host or theme registers its component with
/// <c>ReplaceTemplate&lt;FormTemplate&lt;TForm&gt;, TComponent&gt;()</c>; a registered form without a component stops the host at start.
/// </summary>
/// <typeparam name="TForm">The form type registered with <c>AddForm</c>.</typeparam>
public abstract class FormTemplate<TForm> : ForgeTemplate<FormModel<TForm>>
    where TForm : class;
