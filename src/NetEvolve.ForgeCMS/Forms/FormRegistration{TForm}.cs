namespace NetEvolve.ForgeCMS.Forms;

using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <inheritdoc cref="FormRegistration"/>
internal sealed class FormRegistration<TForm> : FormRegistration
    where TForm : class, new()
{
    internal FormRegistration(string name)
        : base(name, typeof(TForm)) { }

    internal override Type Slot => typeof(FormTemplate<TForm>);

    internal override object Create() => new TForm();

    internal override ForgeModel Model(
        object form,
        IReadOnlyDictionary<string, IReadOnlyList<string>> errors,
        Uri actionUrl,
        string antiforgeryToken,
        string timestamp,
        bool succeeded
    ) =>
        new FormModel<TForm>(
            (TForm)form,
            errors,
            actionUrl,
            FormFields.Antiforgery,
            antiforgeryToken,
            FormFields.Timestamp,
            timestamp,
            FormFields.Honeypot,
            succeeded
        );
}
