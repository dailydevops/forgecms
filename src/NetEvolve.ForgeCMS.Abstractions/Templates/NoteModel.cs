namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using Microsoft.AspNetCore.Components;

/// <summary>Model of <see cref="NoteDirective"/>, bound from <c>:::note{kind="warning"}</c> and its inner content.</summary>
/// <param name="Kind">The value of the <c>kind</c> attribute.</param>
/// <param name="Content">The rendered inner content.</param>
public sealed record NoteModel(string Kind, RenderFragment Content) : ForgeModel;
