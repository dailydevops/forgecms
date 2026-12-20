namespace NetEvolve.ForgeCMS.Robots;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Looks once at start whether the web root holds a <c>robots.txt</c>; the file is delivered before the core, so the core document is hidden. It
/// is logged and reported, never an error. A file added later is not seen.
/// </summary>
internal sealed partial class RobotsStartup(
    IOptions<ForgeCmsOptions> options,
    IServiceProvider provider,
    ILogger<RobotsStartup> logger
) : IHostedService
{
    internal const string DiagnosticsOwner = "core.robots.file";

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!options.Value.Robots.Enabled)
        {
            return Task.CompletedTask;
        }

        try
        {
            if (RobotsStaticFile.Find(provider) is { } file)
            {
                var name = RobotsStaticFile.Display(provider, file);
                LogHidden(logger, LogText.Clean(name), RobotsModelFactory.Address);
                provider
                    .GetService<IContentDiagnosticsSink>()
                    ?.ReplaceForSource(
                        DiagnosticsOwner,
                        name,
                        [
                            new ContentDiagnosticEntry(
                                ContentDiagnosticSeverity.Warning,
                                ContentDiagnosticCodes.RobotsFileHidden,
                                name,
                                null,
                                null,
                                $"The file '{name}' is served at '{RobotsModelFactory.Address}' before the core; the core robots.txt is hidden."
                            )
                            {
                                Arguments = ContentDiagnosticArguments.Of(
                                    ("file", name),
                                    ("address", RobotsModelFactory.Address)
                                ),
                            },
                        ]
                    );
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogCheckFailed(logger, ex);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The file '{File}' in the web root is served at '{Address}' before the core; the core robots.txt document is hidden."
    )]
    private static partial void LogHidden(ILogger logger, string file, string address);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The web root could not be checked for a robots.txt file.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
