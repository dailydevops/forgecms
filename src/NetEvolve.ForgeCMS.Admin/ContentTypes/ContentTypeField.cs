namespace NetEvolve.ForgeCMS.Admin.ContentTypes;

using System.ComponentModel.DataAnnotations;

/// <summary>A form field generated from a property of a content type.</summary>
/// <param name="Name">The property name.</param>
/// <param name="Label">The label: the display name, otherwise the property name.</param>
/// <param name="InputType">The HTML input type, or <see langword="select"/> for enums.</param>
/// <param name="Required">Whether the property is marked <see cref="RequiredAttribute"/>.</param>
/// <param name="Options">The enum names for <see langword="select"/>, otherwise empty.</param>
public sealed record ContentTypeField(
    string Name,
    string Label,
    string InputType,
    bool Required,
    IReadOnlyList<string> Options
);
