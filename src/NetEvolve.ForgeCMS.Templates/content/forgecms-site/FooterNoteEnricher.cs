namespace ForgeSiteProject;

using NetEvolve.ForgeCMS.Abstractions.Enrichers;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Attaches the footer note from the site settings to the footer model before the footer renders.</summary>
/// <param name="settings">The typed site settings.</param>
public sealed class FooterNoteEnricher(ISiteSettings<FooterSettings> settings) : IModelEnricher<FooterModel>
{
    /// <inheritdoc />
    public async ValueTask<ForgeModel> EnrichAsync(FooterModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        var footer = await settings.GetAsync(cancellationToken).ConfigureAwait(false);
        return model.WithExtension(new FooterNote(footer.Note));
    }
}
