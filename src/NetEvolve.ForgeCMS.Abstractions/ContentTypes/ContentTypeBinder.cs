namespace NetEvolve.ForgeCMS.Abstractions.ContentTypes;

using System.Collections;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Binds the front matter of a content item to a content type class and validates it with DataAnnotations.</summary>
internal static class ContentTypeBinder
{
    internal static object Bind(ContentItem item, Type type, out List<ContentFieldError> errors)
    {
        var instance = Activator.CreateInstance(type)!;
        var found = new List<ContentFieldError>();
        errors = found;

        // Front matter keys win; the typed members of the item fill the gaps (Title, Date, Draft, Order).
        var source = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Title"] = item.Title,
            ["Date"] = item.Date,
            ["Draft"] = item.Draft,
            ["Order"] = item.Order,
        };
        foreach (var (key, value) in item.Metadata)
        {
            source[key] = value;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (
                property.SetMethod is not { IsPublic: true }
                || !source.TryGetValue(property.Name, out var raw)
                || raw is null
            )
            {
                continue;
            }

            try
            {
                property.SetValue(instance, Convert(raw, property.PropertyType));
            }
            catch (Exception ex)
                when (ex
                        is FormatException
                            or InvalidCastException
                            or OverflowException
                            or ArgumentException
                            or NotSupportedException
                )
            {
                found.Add(
                    new ContentFieldError(property.Name, $"'{raw}' is not a valid {property.PropertyType.Name}.")
                );
            }
        }

        var results = new List<ValidationResult>();
        _ = Validator.TryValidateObject(
            instance,
            new ValidationContext(instance),
            results,
            validateAllProperties: true
        );
        foreach (var result in results)
        {
            var message = result.ErrorMessage ?? "Invalid value.";
            var fields = result.MemberNames.Where(n => n.Length > 0).ToArray();
            if (fields.Length == 0)
            {
                found.Add(new ContentFieldError(string.Empty, message));
            }

            foreach (var field in fields.Where(f => !found.Any(e => e.Field == f)))
            {
                found.Add(new ContentFieldError(field, message));
            }
        }

        return instance;
    }

    private static object? Convert(object value, Type target)
    {
        var type = Nullable.GetUnderlyingType(target) ?? target;
        if (type.IsInstanceOfType(value))
        {
            return value;
        }

        if (
            type != typeof(string)
            && type.GetInterface("IEnumerable`1") is { } enumerable
            && value is IEnumerable items and not string
        )
        {
            var element = enumerable.GetGenericArguments()[0];
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element))!;
            foreach (var entry in items)
            {
                _ = list.Add(Convert(entry, element));
            }

            if (type.IsArray)
            {
                var array = Array.CreateInstance(element, list.Count);
                list.CopyTo(array, 0);
                return array;
            }

            return list;
        }

        var text = System.Convert.ToString(value, CultureInfo.InvariantCulture)!;
        return type.IsEnum
            ? Enum.Parse(type, text, ignoreCase: true)
            : TypeDescriptor.GetConverter(type).ConvertFromInvariantString(text);
    }
}
