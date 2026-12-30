namespace NetEvolve.ForgeCMS.Forms;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Bound from <c>:::form{name="contact"}</c>.</summary>
/// <param name="Name">The name of the form, as given to <c>AddForm</c>.</param>
internal sealed record FormDirectiveModel(string Name) : ForgeModel;
