namespace NetEvolve.ForgeCMS.Forms;

using System.ComponentModel;
using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>One registered form: its type, the properties that are bound and how the model is built.</summary>
internal abstract class FormRegistration
{
    private protected FormRegistration(string name, Type formType)
    {
        Name = name;
        FormType = formType;
        Properties =
        [
            .. formType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static p =>
                    p is { CanWrite: true, SetMethod.IsPublic: true } && p.GetIndexParameters().Length == 0
                ),
        ];
        var unsupported = Properties.FirstOrDefault(static p => !IsSupported(p.PropertyType));
        if (unsupported is not null)
        {
            throw new ArgumentException(
                $"The property '{unsupported.Name}' of form '{formType.Name}' has the type {unsupported.PropertyType.Name}, which a form field cannot bind. Use a string, a number, a bool, an enum, a date or a Nullable of these.",
                nameof(formType)
            );
        }
    }

    internal string Name { get; }

    internal Type FormType { get; }

    internal PropertyInfo[] Properties { get; }

    /// <summary>Gets the slot type that renders the form: <c>FormTemplate&lt;TForm&gt;</c>.</summary>
    internal abstract Type Slot { get; }

    internal abstract object Create();

    internal abstract ForgeModel Model(
        object form,
        IReadOnlyDictionary<string, IReadOnlyList<string>> errors,
        Uri actionUrl,
        string antiforgeryToken,
        string timestamp,
        bool succeeded
    );

    private static bool IsSupported(Type type)
    {
        var inner = Nullable.GetUnderlyingType(type) ?? type;
        return inner == typeof(string)
            || inner == typeof(bool)
            || inner.IsEnum
            || (
                inner != typeof(object)
                && TypeDescriptor.GetConverter(inner).CanConvertFrom(typeof(string))
                && inner.IsValueType
            );
    }
}
