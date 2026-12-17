namespace NetEvolve.ForgeCMS.Markdown.Directives;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Directive registration on the ForgeCMS builder.</summary>
public static class ForgeDirectiveBuilderExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TDirective"/> under <paramref name="name"/>, for use as <c>:::name{attr="value"}</c> and
    /// <c>::name{attr="value"}</c>. The model is taken from the directive's <c>ForgeDirective&lt;TModel&gt;</c> base type:
    /// constructor parameters of type <see cref="string"/> bind attributes by name (case-insensitive, missing means empty),
    /// the single <see cref="RenderFragment"/> parameter receives the inner content. The last registration of a name wins.
    /// </summary>
    /// <typeparam name="TDirective">A type deriving from <c>ForgeDirective&lt;TModel&gt;</c>.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="name">The directive name: letters, digits and <c>-</c>.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">The name is invalid, the type is no directive, or the model constructor is unsupported.</exception>
    public static IForgeCmsBuilder AddDirective<TDirective>(this IForgeCmsBuilder builder, string name)
        where TDirective : ComponentBase
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(name);

        // Built eagerly so that an invalid registration fails here, not at the first render.
        var registration = DirectiveRegistration.Create(name, typeof(TDirective));
        _ = builder.Services.Configure<DirectiveOptions>(o => o.Registrations[name] = registration);
        return builder;
    }
}
