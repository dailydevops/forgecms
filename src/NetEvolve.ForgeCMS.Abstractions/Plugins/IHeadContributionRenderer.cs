namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Renders the head contributions of the plugins. The core implements it; <see cref="HeadContributions"/> calls it.</summary>
public interface IHeadContributionRenderer
{
    /// <summary>
    /// Renders every contribution on its own, ordered by plugin name, and joins the results. A contribution that throws is left out
    /// with a logged warning; this method does not throw because of a contribution.
    /// </summary>
    /// <param name="model">The model passed to every contribution.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The HTML markup; empty when no plugin contributes.</returns>
    ValueTask<string> RenderAsync(HeadModel model, CancellationToken cancellationToken);
}
