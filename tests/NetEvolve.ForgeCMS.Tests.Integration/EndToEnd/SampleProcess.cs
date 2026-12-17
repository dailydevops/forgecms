namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Diagnostics;
using System.Text;

/// <summary>
/// One run of the already built sample (<c>dotnet ForgeCMS.Sample.dll</c> from the test output, which holds the sample and its
/// runtime files) with its own temporary directory: <c>content</c> is the content root, <see langword="out"/> the default export target.
/// </summary>
internal sealed class SampleProcess : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    internal SampleProcess()
    {
        Base = Path.Combine(Path.GetTempPath(), "forgecms-e2e-export-" + Guid.NewGuid().ToString("N"));
        Root = Path.Combine(Base, "content");
        Target = Path.Combine(Base, "out");
        SiteContent.WriteDefault(Root);
    }

    internal string Base { get; }

    internal string Root { get; }

    internal string Target { get; }

    /// <summary>Starts the sample with <paramref name="arguments"/> and waits for it to end; it is killed (with its children) after the time limit.</summary>
    internal static async Task<RunResult> RunAsync(
        string root,
        string environment,
        string[] arguments,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var dll = Path.Combine(AppContext.BaseDirectory, "ForgeCMS.Sample.dll");
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            // Not inside any directory the test writes to; the export refuses a target inside the host's content root.
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(dll);
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
        info.Environment["ForgeCms__ContentRoot"] = root;
        _ = info.Environment.Remove("ASPNETCORE_URLS");
        _ = info.Environment.Remove("ASPNETCORE_HTTP_PORTS");

        var output = new StringBuilder();
        var errors = new StringBuilder();
        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) => Append(output, e.Data);
        process.ErrorDataReceived += (_, e) => Append(errors, e.Data);
        _ = process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Limit);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            throw new TimeoutException($"The sample did not end in time.{Environment.NewLine}{output}{errors}");
        }

        return new RunResult(process.ExitCode, output.ToString(), errors.ToString());
    }

    private static void Append(StringBuilder builder, string? line)
    {
        if (line is not null)
        {
            lock (builder)
            {
                _ = builder.AppendLine(line);
            }
        }
    }

    internal Task<RunResult> RunAsync(
        string environment,
        CancellationToken cancellationToken,
        params string[] arguments
    ) => RunAsync(Root, environment, arguments, cancellationToken);

    /// <summary>All files below <paramref name="directory"/> as relative paths with forward slashes.</summary>
    internal static string[] Files(string directory) =>
        Directory.Exists(directory)
            ?
            [
                .. Directory
                    .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                    .Select(f => Path.GetRelativePath(directory, f).Replace('\\', '/'))
                    .Order(StringComparer.Ordinal),
            ]
            : [];

    public void Dispose()
    {
        try
        {
            Directory.Delete(Base, recursive: true);
        }
        catch (IOException)
        {
            // best effort: a temp directory left behind is harmless
        }
    }

    internal sealed record RunResult(int ExitCode, string Output, string Errors)
    {
        public override string ToString() =>
            $"exit {ExitCode}{Environment.NewLine}stdout:{Environment.NewLine}{Output}stderr:{Environment.NewLine}{Errors}";
    }
}
