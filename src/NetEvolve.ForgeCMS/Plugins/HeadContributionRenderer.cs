namespace NetEvolve.ForgeCMS.Plugins;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// Renders each head contribution with its own <see cref="HtmlRenderer"/>, so one that throws costs only its own output.
/// The markup of a contribution is what its component rendered, which encodes every value it writes.
/// </summary>
internal sealed partial class HeadContributionRenderer(
    IServiceScopeFactory scopes,
    ILoggerFactory loggers,
    IEnumerable<ForgePluginRegistration> plugins
) : IHeadContributionRenderer
{
    public async ValueTask<string> RenderAsync(HeadModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        cancellationToken.ThrowIfCancellationRequested();

        var logger = loggers.CreateLogger<HeadContributionRenderer>();
        var markup = new System.Text.StringBuilder();
        foreach (var plugin in ForgePluginSet.Ordered(plugins))
        {
            foreach (var contribution in plugin.HeadContributions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    _ = markup.Append(await RenderOneAsync(contribution, model).ConfigureAwait(false));
                }
                catch (Exception ex)
                    when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    LogFailed(logger, plugin.Name, contribution.Name, ex);
                }
            }
        }

        return markup.ToString();
    }

    private async Task<string> RenderOneAsync(Type contribution, HeadModel model)
    {
        // Registered as a singleton: the renderer needs scoped services, which the root provider refuses when scopes are validated.
        var scope = scopes.CreateAsyncScope();
        await using var _ = scope.ConfigureAwait(false);
        var renderer = new HtmlRenderer(scope.ServiceProvider, loggers);
        await using (renderer.ConfigureAwait(false))
        {
            var parameters = ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(HeadContribution.Model)] = model }
            );
            return await renderer
                .Dispatcher.InvokeAsync(async () =>
                    // ToHtmlString() asserts the renderer's dispatcher; ConfigureAwait(false) would resume it on a thread-pool thread when the render completes asynchronously (#562).
                    (await renderer.RenderComponentAsync(contribution, parameters).ConfigureAwait(true)).ToHtmlString()
                )
                .ConfigureAwait(false);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The head contribution {Contribution} of the plugin {Plugin} failed and is left out of the page."
    )]
    private static partial void LogFailed(ILogger logger, string plugin, string contribution, Exception exception);
}
