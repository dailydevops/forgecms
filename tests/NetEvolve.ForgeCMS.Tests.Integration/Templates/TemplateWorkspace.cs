namespace NetEvolve.ForgeCMS.Tests.Integration.Templates;

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TUnit.Core.Interfaces;

/// <summary>
/// Packs the repository projects into a temporary local feed, installs the packed templates into a private template hive and
/// instantiates and builds them. Nothing touches the checkout's obj and bin folders, the user's template hive or a fixed package version.
/// </summary>
public sealed partial class TemplateWorkspace : IAsyncInitializer, IAsyncDisposable
{
    internal const string NuGetOrg = "https://api.nuget.org/v3/index.json";

    // The projects the generated projects reference, in dependency order, and the template package itself.
    private static readonly string[] Projects =
    [
        "NetEvolve.ForgeCMS.Abstractions",
        "NetEvolve.ForgeCMS",
        "NetEvolve.ForgeCMS.FlatFile",
        "NetEvolve.ForgeCMS.Theme.Default",
        "NetEvolve.ForgeCMS.Templates",
    ];

    private readonly Dictionary<string, Task<string>> _generated = [];
    private readonly Dictionary<string, Task<string>> _built = [];
    private readonly Lock _gate = new();
    private string _work = string.Empty;

    /// <summary>Gets the unique prerelease version every package of this run carries.</summary>
    public string Version { get; } = "0.0.0-templates." + Guid.NewGuid().ToString("N")[..8];

    /// <summary>Gets a value indicating whether nuget.org cannot be reached, so that nothing can be restored.</summary>
    public string? Unavailable { get; private set; }

    private string Feed => Path.Combine(_work, "feed");

    private string Hive => Path.Combine(_work, "hive");

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(40));
        var token = timeout.Token;

        Unavailable = await ProbeAsync(token).ConfigureAwait(false);
        if (Unavailable is not null)
        {
            return;
        }

        _work = Path.Combine(Path.GetTempPath(), "forgecms-templates-" + Guid.NewGuid().ToString("N"));
        var root = FindRepositoryRoot();
        var repository = Path.Combine(_work, "repo");
        CopySources(root, repository);

        // The generated projects live next to the copy, never below it: they must not inherit Directory.Packages.props.
        _ = Directory.CreateDirectory(Feed);
        foreach (var project in Projects)
        {
            var file = Path.Combine(repository, "src", project, project + ".csproj");
            _ = await RunAsync(
                    _work,
                    [
                        "pack",
                        file,
                        "-c",
                        "Release",
                        "-o",
                        Feed,
                        $"-p:Version={Version}",
                        "-p:GeneratePackageOnBuild=false",
                    ],
                    token
                )
                .ConfigureAwait(false);
        }

        var package = Directory.GetFiles(Feed, $"NetEvolve.ForgeCMS.Templates.{Version}.nupkg").Single();
        _ = await RunAsync(_work, ["new", "install", package, "--debug:custom-hive", Hive], token)
            .ConfigureAwait(false);
    }

    /// <summary>Instantiates the template <paramref name="shortName"/> once and returns the project directory.</summary>
    /// <param name="shortName">The short name of the template.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The directory of the generated project.</returns>
    public Task<string> GenerateAsync(string shortName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_generated.TryGetValue(shortName, out var task))
            {
                task = _generated[shortName] = Instantiate(shortName, null, ProjectName(shortName), cancellationToken);
            }

            return task;
        }
    }

    /// <summary>Instantiates the template with an explicit <c>ForgeCmsVersion</c> into a directory of its own.</summary>
    /// <param name="shortName">The short name of the template.</param>
    /// <param name="forgeCmsVersion">The value of the parameter.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The directory of the generated project.</returns>
    public Task<string> GenerateAsync(string shortName, string forgeCmsVersion, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Instantiate(shortName, forgeCmsVersion, "Explicit." + ProjectName(shortName), cancellationToken);
    }

    /// <summary>Instantiates and builds the template under a project name with hyphens.</summary>
    /// <param name="shortName">The short name of the template.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The directory of the built project.</returns>
    public Task<string> BuildHyphenatedAsync(string shortName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var key = shortName + "-hyphenated";
            if (!_built.TryGetValue(key, out var task))
            {
                task = _built[key] = BuildHyphenated(shortName, cancellationToken);
            }

            return task;
        }
    }

    /// <summary>Gets the hyphenated name <see cref="BuildHyphenatedAsync"/> gives the project.</summary>
    /// <param name="shortName">The short name of the template.</param>
    /// <returns>A dotted project name with hyphens.</returns>
    public static string HyphenatedName(string shortName) => "Acme-Web.My-" + ProjectName(shortName)["Acme.".Length..];

    /// <summary>Builds the generated project once against the temporary feed and nuget.org.</summary>
    /// <param name="shortName">The short name of the template.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The directory of the built project.</returns>
    public Task<string> BuildAsync(string shortName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_built.TryGetValue(shortName, out var task))
            {
                task = _built[shortName] = Build(shortName, cancellationToken);
            }

            return task;
        }
    }

    /// <summary>Gets the name the generated project gets.</summary>
    /// <param name="shortName">The short name of the template.</param>
    /// <returns>A dotted project name.</returns>
    public static string ProjectName(string shortName)
    {
        ArgumentNullException.ThrowIfNull(shortName);
        var suffix = shortName["forgecms-".Length..];
        return "Acme." + char.ToUpperInvariant(suffix[0]) + suffix[1..];
    }

    /// <summary>Lists the files of a generated project, relative and sorted, without build output.</summary>
    /// <param name="directory">The project directory.</param>
    /// <returns>One path per line.</returns>
    public static string Tree(string directory) =>
        string.Join(
            '\n',
            Directory
                .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
                .Where(f =>
                    !f.StartsWith("bin/", StringComparison.Ordinal) && !f.StartsWith("obj/", StringComparison.Ordinal)
                )
                .Order(StringComparer.Ordinal)
        );

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_work.Length > 0)
        {
            DeleteFromPackageCache();
            await Task.Run(() =>
                {
                    try
                    {
                        Directory.Delete(_work, recursive: true);
                    }
                    catch (IOException)
                    {
                        // Best effort: a left-over temp folder is harmless, a failing cleanup must not fail the run.
                    }
                })
                .ConfigureAwait(false);
        }
    }

    private async Task<string> Instantiate(
        string shortName,
        string? forgeCmsVersion,
        string name,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var suffix = forgeCmsVersion is not null ? "-explicit" : string.Empty;
        if (name.Contains('-', StringComparison.Ordinal))
        {
            suffix = "-hyphenated";
        }

        var output = Path.Combine(_work, "gen", shortName + suffix);
        List<string> args = ["new", shortName, "-n", name, "-o", output, "--debug:custom-hive", Hive];
        if (forgeCmsVersion is not null)
        {
            args.AddRange(["--ForgeCmsVersion", forgeCmsVersion]);
        }

        _ = await RunAsync(_work, args, cancellationToken).ConfigureAwait(false);
        return output;
    }

    private async Task<string> Build(string shortName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = await GenerateAsync(shortName, cancellationToken).ConfigureAwait(false);
        return await BuildIn(directory, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> BuildHyphenated(string shortName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = await Instantiate(shortName, null, HyphenatedName(shortName), cancellationToken)
            .ConfigureAwait(false);
        return await BuildIn(directory, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> BuildIn(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await RunAsync(
                directory,
                ["build", "-c", "Release", "--source", Feed, "--source", NuGetOrg],
                cancellationToken
            )
            .ConfigureAwait(false);
        return directory;
    }

    /// <summary>Runs <c>dotnet</c> and fails with the complete output when the exit code is not 0.</summary>
    internal static async Task<string> RunAsync(
        string directory,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var process = Start(directory, arguments);
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) => Append(output, e.Data);
        process.ErrorDataReceived += (_, e) => Append(output, e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        var text = output.ToString();
        return process.ExitCode == 0
            ? text
            : throw new InvalidOperationException(
                $"dotnet {string.Join(' ', arguments)} failed ({process.ExitCode}):\n{text}"
            );
    }

    internal static Process Start(string directory, IEnumerable<string> arguments) =>
        Process.Start(CreateStartInfo(directory, arguments))
        ?? throw new InvalidOperationException("dotnet did not start.");

    internal static ProcessStartInfo CreateStartInfo(string directory, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        StripCoverageProfiler(start.Environment);
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        return start;
    }

    /// <summary>
    /// Removes the code coverage profiler variables, so that the child processes are not instrumented: otherwise the copies of the
    /// sources below the temporary folder end up as a second set of classes in the cobertura file and skew the reported coverage.
    /// </summary>
    internal static void StripCoverageProfiler(IDictionary<string, string?> environment)
    {
        foreach (var name in environment.Keys.Where(IsCoverageProfilerVariable).ToArray())
        {
            _ = environment.Remove(name);
        }
    }

    internal static bool IsCoverageProfilerVariable(string name) =>
        name.StartsWith("CODE_COVERAGE_", StringComparison.Ordinal)
        || name.StartsWith("CORECLR_", StringComparison.Ordinal)
        || name.StartsWith("COR_", StringComparison.Ordinal)
        || name.StartsWith("MicrosoftInstrumentationEngine_", StringComparison.Ordinal);

    private static void Append(StringBuilder output, string? line)
    {
        if (line is not null)
        {
            lock (output)
            {
                _ = output.AppendLine(line);
            }
        }
    }

    private static async Task<string?> ProbeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var response = await client.GetAsync(new Uri(NuGetOrg), cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? null : $"nuget.org answered {(int)response.StatusCode}.";
        }
        catch (HttpRequestException exception)
        {
            return "nuget.org is not reachable: " + exception.Message;
        }
        catch (TaskCanceledException)
        {
            return "nuget.org did not answer within 10 seconds.";
        }
    }

    // Packing runs on a private copy: building in the checkout's obj and bin folders collides with other builds (MSB3026).
    private static void CopySources(string root, string target)
    {
        _ = Directory.CreateDirectory(target);
        foreach (
            var name in new[] { "Directory.Build.props", "Directory.Packages.props", "global.json", "nuget.config" }
        )
        {
            var file = Path.Combine(root, name);
            if (File.Exists(file))
            {
                File.Copy(file, Path.Combine(target, name));
            }
        }

        foreach (var project in Projects)
        {
            CopyDirectory(Path.Combine(root, "src", project), Path.Combine(target, "src", project));
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        _ = Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            var name = Path.GetFileName(directory);
            if (name is not ("bin" or "obj" or "node_modules"))
            {
                CopyDirectory(directory, Path.Combine(target, name));
            }
        }
    }

    // The packages of this run sit in the global package cache after the restore of the generated projects: remove them again.
    private void DeleteFromPackageCache()
    {
        var cache = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        if (!Directory.Exists(cache))
        {
            return;
        }

        try
        {
            // The cache folders are lower case; the version of this run is unique, so only its own folders are removed.
            foreach (
                var package in new DirectoryInfo(cache)
                    .EnumerateDirectories()
                    .Where(d => Projects.Contains(d.Name, StringComparer.OrdinalIgnoreCase))
            )
            {
                var folder = Path.Combine(package.FullName, Version);
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
        }
        catch (IOException)
        {
            // Best effort, see DisposeAsync.
        }
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("ForgeCMS.slnx not found above the test output.");
    }

    /// <summary>Replaces the run-specific version, so that a snapshot does not change from run to run.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with <c>{ForgeCmsVersion}</c> in place of the version.</returns>
    public string Scrub(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace(Version, "{ForgeCmsVersion}", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"Now listening on: (?<url>http://127\.0\.0\.1:\d+)")]
    internal static partial Regex Listening();
}
