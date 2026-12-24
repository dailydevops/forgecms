namespace NetEvolve.ForgeCMS.Plugins.GitHub;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Caching;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Registration of the GitHub plugin.</summary>
public static class GitHubExtensions
{
    /// <summary>The most repositories the host may list.</summary>
    public const int MaxRepositories = 20;

    /// <summary>The configuration key of the optional token (environment variable <c>ForgeCMS__GitHub__Token</c>).</summary>
    public const string TokenKey = "ForgeCMS:GitHub:Token";

    /// <summary>
    /// Adds the plugin and its background service. Only the listed repositories are ever fetched.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <param name="repositories">The allow-list, as <c>owner/name</c> (letters, digits, <c>-</c>, <c>_</c>, <c>.</c>); at most <see cref="MaxRepositories"/>.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    /// <exception cref="ArgumentException">A name is invalid or there are too many; the host does not start.</exception>
    public static IForgeCmsBuilder AddGitHub(this IForgeCmsBuilder builder, IEnumerable<string> repositories)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(repositories);

        var list = repositories.ToArray();
        if (list.Length > MaxRepositories)
        {
            throw new ArgumentException(
                $"At most {MaxRepositories} GitHub repositories may be listed.",
                nameof(repositories)
            );
        }

        if (list.Any(n => !GitHubRepositoryName.IsValid(n)))
        {
            throw new ArgumentException(
                "A GitHub repository name must be 'owner/name' with letters, digits, '-', '_' and '.' only (owner up to 39, name up to 100 characters).",
                nameof(repositories)
            );
        }

        var unique = list.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return builder
            .ConfigureServices(services =>
            {
                _ = services.AddSingleton(new GitHubOptions(unique));
                _ = services.AddSingleton<GitHubSnapshot>();
                _ = services.AddSingleton(sp => new GitHubDiagnostics(sp.GetService<IContentDiagnosticsSink>()));
                _ = services.AddHostedService(sp => new GitHubRefreshService(
                    unique,
                    new GitHubClient(
                        GitHubClient.CreateHandler(),
                        sp.GetService<IConfiguration>()?[TokenKey],
                        sp.GetService<TimeProvider>() ?? TimeProvider.System
                    ),
                    sp.GetRequiredService<GitHubSnapshot>(),
                    sp.GetRequiredService<GitHubDiagnostics>(),
                    sp.GetRequiredService<ISiteCacheInvalidator>(),
                    sp.GetRequiredService<ILogger<GitHubRefreshService>>(),
                    (delay, ct) => Task.Delay(delay, sp.GetService<TimeProvider>() ?? TimeProvider.System, ct)
                ));
            })
            .AddForgeCmsPlugin<GitHubPlugin>();
    }
}
