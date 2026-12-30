namespace NetEvolve.ForgeCMS.Abstractions.ContentTypes;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Content type registration on the ForgeCMS builder.</summary>
public static class ForgeCmsBuilderContentTypeExtensions
{
    /// <summary>
    /// Registers <typeparamref name="T"/> as the content type <paramref name="name"/>. The collection with the same
    /// name uses it. Registering the same name and type twice has no further effect.
    /// </summary>
    /// <typeparam name="T">A class with a public parameterless constructor and public settable properties.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="name">The content type name.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">The name is empty or already registered for another type.</exception>
    public static IForgeCmsBuilder AddContentType<T>(this IForgeCmsBuilder builder, string name)
        where T : class, new()
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var existing = builder.Services.FirstOrDefault(d => d.ServiceType == typeof(ContentTypeRegistry));
        if (existing?.ImplementationInstance is not ContentTypeRegistry registry)
        {
            registry = new ContentTypeRegistry();
            _ = builder.Services.AddSingleton(registry);
        }

        registry.Add(name, typeof(T));
        return builder;
    }
}
