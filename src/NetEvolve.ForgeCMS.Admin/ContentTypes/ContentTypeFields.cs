namespace NetEvolve.ForgeCMS.Admin.ContentTypes;

using System.ComponentModel.DataAnnotations;
using System.Reflection;

/// <summary>Generates the form fields of a content type.</summary>
public static class ContentTypeFields
{
    /// <summary>Gets one field per public settable property, in declaration order.</summary>
    /// <param name="type">The content type class.</param>
    /// <returns>The fields.</returns>
    public static IReadOnlyList<ContentTypeField> For(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return
        [
            .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.SetMethod is { IsPublic: true })
                .Select(p =>
                {
                    var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
                    var input = t switch
                    {
                        _ when t == typeof(bool) => "checkbox",
                        _ when t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(DateOnly) => "date",
                        _ when t.IsEnum => "select",
                        _ when t != typeof(char) && Type.GetTypeCode(t) is >= TypeCode.SByte and <= TypeCode.Decimal =>
                            "number",
                        _ => "text",
                    };
                    return new ContentTypeField(
                        p.Name,
                        p.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? p.Name,
                        input,
                        p.IsDefined(typeof(RequiredAttribute)),
                        t.IsEnum ? Enum.GetNames(t) : []
                    );
                }),
        ];
    }
}
