namespace NetEvolve.ForgeCMS.Export;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// The checks every directory that ForgeCMS writes files into must pass: not the application directory, the content root or
/// a protected directory of a store (in either direction), not a symbolic link or reached through one, and not a content
/// root itself. Shared by the static export and the static-on-demand store, so that there is one copy of the rules.
/// </summary>
internal static class OutputDirectoryGuard
{
    /// <summary>
    /// Validates <paramref name="directory"/> and returns its full path without trailing separator. Nothing is created.
    /// </summary>
    /// <param name="directory">The directory chosen by the operator.</param>
    /// <param name="name">How messages call the directory, for example <c>output directory</c>.</param>
    /// <param name="subject">How messages call the feature, for example <c>The export</c>.</param>
    /// <param name="hostConfiguration">The host configuration (<c>ForgeCms:ContentRoot</c>).</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="provider">The service provider that yields the <see cref="IProtectedDirectoryProvider"/> instances.</param>
    /// <param name="paramName">The parameter name of the <see cref="ArgumentException"/>.</param>
    /// <param name="additionalGuarded">More directories the target must not be, contain or lie inside.</param>
    /// <param name="isAuditDirectory">
    /// <see langword="true"/> when the audit directory itself is validated: it is then not guarded against itself and a host
    /// without a protected directory provider passes. Every other target must not be, contain or lie inside the audit directory.
    /// </param>
    /// <param name="isMetricsDirectory">
    /// <see langword="true"/> when the metrics directory itself is validated; the same rules as for the audit directory. Every
    /// other target, the audit directory included, must not be, contain or lie inside the metrics directory.
    /// </param>
    /// <exception cref="ArgumentException">The directory is not allowed.</exception>
    /// <exception cref="InvalidOperationException">A protected directory provider is missing or fails (fails closed).</exception>
    internal static string Validate(
        string directory,
        string name,
        string subject,
        IConfiguration hostConfiguration,
        IHostEnvironment environment,
        IServiceProvider provider,
        string paramName,
        IEnumerable<string>? additionalGuarded = null,
        bool isAuditDirectory = false,
        bool isMetricsDirectory = false
    )
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var real = OutputPaths.RealPath(full);
        var contentRoot = hostConfiguration["ForgeCms:ContentRoot"] is { Length: > 0 } configured
            ? configured
            : "content";
        foreach (
            var guarded in new[]
            {
                AppContext.BaseDirectory,
                environment.ContentRootPath,
                Path.GetFullPath(contentRoot, environment.ContentRootPath),
            }
                .Concat(
                    AnnouncedDirectories(subject, provider, requireProvider: !isAuditDirectory && !isMetricsDirectory)
                )
                .Concat(isAuditDirectory ? [] : AuditDirectory(provider))
                .Concat(isMetricsDirectory ? [] : MetricsDirectory(provider))
                .Concat(additionalGuarded ?? [])
        )
        {
            var other = OutputPaths.RealPath(guarded);
            if (OutputPaths.IsSameOrBelow(real, other) || OutputPaths.IsSameOrBelow(other, real))
            {
                throw new ArgumentException(
                    $"The {name} must not be, contain or lie inside the content root or the application directory.",
                    paramName
                );
            }
        }

        // Every existing part of the path, up to the root; a dangling link counts, parts that do not exist yet do not.
        // A full path always has a root, so the span form needs no null fallback.
        var rootLength = Path.GetPathRoot(full.AsSpan()).Length;
        var current = full[..rootLength];
        foreach (
            var part in full[rootLength..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
        )
        {
            current = Path.Combine(current, part);
            if (new DirectoryInfo(current).LinkTarget is not null)
            {
                throw new ArgumentException(
                    $"The {name} must not be or be reached through a symbolic link or junction; '{LogText.Clean(part)}' is one.",
                    paramName
                );
            }
        }

        // Top level only (cheap): a directory that directly holds a site configuration is a content root.
        if (File.Exists(Path.Combine(real, "forgecms.yaml")))
        {
            throw new ArgumentException(
                $"The {name} must not contain a forgecms.yaml; it looks like a content root.",
                paramName
            );
        }

        return full;
    }

    // The audit directory is protected like a store directory: nothing else may be written into it.
    private static string[] AuditDirectory(IServiceProvider provider) =>
        provider.GetService<IOptions<ForgeCmsOptions>>()?.Value.Audit.DataDirectory is { Length: > 0 } directory
        && !string.IsNullOrWhiteSpace(directory)
            ? [Path.GetFullPath(directory)]
            : [];

    // The metrics directory is protected the same way.
    private static string[] MetricsDirectory(IServiceProvider provider) =>
        provider.GetService<IOptions<ForgeCmsOptions>>()?.Value.Metrics.DataDirectory is { Length: > 0 } directory
        && !string.IsNullOrWhiteSpace(directory)
            ? [Path.GetFullPath(directory)]
            : [];

    /// <summary>
    /// The union of the directories the stores announce. Fails closed: no provider, a provider that throws, or an
    /// entry that is null, empty or not absolute refuses the operation. Messages never contain a path.
    /// </summary>
    private static List<string> AnnouncedDirectories(string subject, IServiceProvider provider, bool requireProvider)
    {
        var result = new List<string>();
        IProtectedDirectoryProvider[] providers;
        try
        {
            providers = [.. provider.GetServices<IProtectedDirectoryProvider>()];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new InvalidOperationException(
                $"{subject} is refused: a protected directory provider could not be created ({LogText.Clean(ex.GetType().Name)}).",
                ex
            );
        }

        if (providers.Length == 0 && requireProvider)
        {
            throw new InvalidOperationException(
                $"{subject} is refused: no protected directory provider is registered. Register an IProtectedDirectoryProvider (a store registers one; a store without protected directories returns none)."
            );
        }

        foreach (var announcer in providers)
        {
            var providerName = LogText.Clean(announcer.GetType().Name);
            IReadOnlyCollection<string>? directories;
            try
            {
                directories = announcer.GetProtectedDirectories();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"{subject} is refused: protected directory provider '{providerName}' failed ({LogText.Clean(ex.GetType().Name)}).",
                    ex
                );
            }

            if (directories is null)
            {
                throw new InvalidOperationException(
                    $"{subject} is refused: protected directory provider '{providerName}' returned no collection."
                );
            }

            foreach (var entry in directories)
            {
                if (string.IsNullOrWhiteSpace(entry) || !Path.IsPathRooted(entry))
                {
                    throw new InvalidOperationException(
                        $"{subject} is refused: protected directory provider '{providerName}' returned an empty or relative directory."
                    );
                }

                result.Add(entry);
            }
        }

        return result;
    }
}
