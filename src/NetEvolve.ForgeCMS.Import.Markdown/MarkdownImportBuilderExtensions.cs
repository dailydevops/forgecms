namespace NetEvolve.ForgeCMS.Import.Markdown;

using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>Registers the Jekyll and Hugo Markdown importer.</summary>
public static class MarkdownImportBuilderExtensions
{
    /// <summary>Enables the importer <c>markdown</c>, which reads a <c>.zip</c> of a Jekyll or Hugo site.</summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IForgeCmsBuilder AddMarkdownImport(this IForgeCmsBuilder builder) =>
        builder.AddImporter<MarkdownSiteImporter>();
}
