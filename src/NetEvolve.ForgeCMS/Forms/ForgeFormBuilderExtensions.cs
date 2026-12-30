namespace NetEvolve.ForgeCMS.Forms;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Form registration on the ForgeCMS builder.</summary>
public static class ForgeFormBuilderExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TForm"/> as the form <paramref name="name"/>. A page embeds it with
    /// <c>:::form{name="contact"}</c> (or the leaf form <c>::form{name="contact"}</c>); the form is rendered for every request, so
    /// the antiforgery token and the timestamp are fresh, and the page is never cached publicly. Visitors post to
    /// <c>/_forgecms/forms/{name}</c>. The public properties with a setter are bound by name and validated with DataAnnotations
    /// (and <c>IValidatableObject</c>). Register the component with <c>ReplaceTemplate&lt;FormTemplate&lt;TForm&gt;, TComponent&gt;()</c>.
    /// The last registration of a name wins.
    /// </summary>
    /// <typeparam name="TForm">The form type: a class with a parameterless constructor.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="name">The form name: letters, digits, <c>-</c> and <c>_</c>, at most 64 characters.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">The name is invalid, or a property has a type that a form field cannot bind.</exception>
    public static IForgeCmsBuilder AddForm<TForm>(this IForgeCmsBuilder builder, string name)
        where TForm : class, new()
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(name);

        if (!FormMarker.IsValidName(name))
        {
            throw new ArgumentException(
                $"The form name '{name}' is invalid; use 1 to 64 letters, digits, '-' and '_'.",
                nameof(name)
            );
        }

        // Built eagerly so that an unsupported property fails here, not at the first request.
        var registration = new FormRegistration<TForm>(name);
        _ = builder.Services.AddFormServices().Configure<FormEndpointOptions>(o => o.Forms[name] = registration);
        return builder;
    }
}
