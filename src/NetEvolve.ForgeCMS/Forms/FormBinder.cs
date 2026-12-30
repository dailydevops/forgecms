namespace NetEvolve.ForgeCMS.Forms;

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Http;

/// <summary>Binds posted fields to the properties of a form and validates the result with DataAnnotations.</summary>
internal static class FormBinder
{
    private const string NotValid = "The value is not valid.";

    internal static Dictionary<string, IReadOnlyList<string>> BindAndValidate(
        FormRegistration registration,
        object form,
        IFormCollection fields
    )
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var failed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in registration.Properties)
        {
            var raw = fields.TryGetValue(property.Name, out var values) ? values.ToString() : null;
            if (!TryConvert(property.PropertyType, raw, out var value))
            {
                Add(errors, property.Name, NotValid);
                _ = failed.Add(property.Name);
                continue;
            }

            property.SetValue(form, value);
        }

        var results = new List<ValidationResult>();
        _ = Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);
        foreach (var result in results)
        {
            var members = result.MemberNames.Any() ? result.MemberNames : [string.Empty];
            foreach (var member in members.Where(m => !failed.Contains(m)))
            {
                Add(errors, member, result.ErrorMessage ?? NotValid);
            }
        }

        return errors.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.Ordinal);
    }

    private static void Add(Dictionary<string, List<string>> errors, string member, string message)
    {
        if (!errors.TryGetValue(member, out var list))
        {
            errors[member] = list = [];
        }

        list.Add(message);
    }

    private static bool TryConvert(Type type, string? raw, out object? value)
    {
        var inner = Nullable.GetUnderlyingType(type) ?? type;
        value = null;
        if (inner == typeof(bool))
        {
            // A checkbox is posted only when it is checked.
            value = raw is not null && !raw.Equals("false", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        if (inner == typeof(string))
        {
            value = raw ?? string.Empty;
            return true;
        }

        if (raw is null)
        {
            // Not posted at all: the property keeps its default.
            value = inner == type ? Activator.CreateInstance(type) : null;
            return true;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            // An empty optional field is null; a required value type cannot be empty.
            return inner != type;
        }

        try
        {
            value = inner.IsEnum
                ? Enum.TryParse(inner, raw, ignoreCase: true, out var parsed) && Enum.IsDefined(inner, parsed!)
                    ? parsed
                    : throw new FormatException()
                : TypeDescriptor.GetConverter(inner).ConvertFromString(null, CultureInfo.InvariantCulture, raw);
            return true;
        }
        catch (Exception ex)
            when (ex is FormatException or NotSupportedException or OverflowException or ArgumentException)
        {
            value = null;
            return false;
        }
    }
}
