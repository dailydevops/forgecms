namespace NetEvolve.ForgeCMS.Abstractions.Import;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Registers importers on the ForgeCMS builder.</summary>
public static class ImportBuilderExtensions
{
    /// <summary>Registers an importer. Identifiers are unique; a duplicate fails when the import service is first used.</summary>
    /// <typeparam name="TImporter">The importer type.</typeparam>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddImporter<TImporter>(this IForgeCmsBuilder builder)
        where TImporter : class, IContentImporter
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IContentImporter, TImporter>());
        return builder;
    }
}
