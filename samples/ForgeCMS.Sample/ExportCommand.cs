namespace ForgeCMS.Sample;

using NetEvolve.ForgeCMS.Export;

/// <summary>
/// The sample's <c>--export &lt;directory&gt; [--overwrite]</c> mode: a host may copy this pattern. The export runs on the built,
/// not started, application, so no port is opened and no hosted service (file watcher, hot reload, link checks) runs.
/// The export API stays the only authority for the target; nothing is deleted here.
/// </summary>
internal sealed record ExportCommand(string Directory, bool Overwrite)
{
    /// <summary>The export finished without failures.</summary>
    internal const int Success = 0;

    /// <summary>The arguments are invalid. Nothing was written.</summary>
    internal const int InvalidArguments = 2;

    /// <summary>The export refused the target. Nothing was written.</summary>
    internal const int Refused = 3;

    /// <summary>The export ran, but at least one page failed.</summary>
    internal const int Failures = 4;

    private const string ExportFlag = "--export";
    private const string OverwriteFlag = "--overwrite";

    /// <summary>
    /// Reads the export arguments. Returns <see langword="null"/> without an error when <c>--export</c> and <c>--overwrite</c> are
    /// absent. The remaining arguments (without the two flags and the directory) are returned for the host builder.
    /// </summary>
    internal static ExportCommand? Parse(string[] args, out string[] hostArgs, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        error = null;
        string? directory = null;
        var overwrite = false;
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case ExportFlag:
                    if (directory is not null)
                    {
                        error = $"'{ExportFlag}' is given more than once.";
                    }
                    else if (
                        i + 1 >= args.Length
                        || string.IsNullOrWhiteSpace(args[i + 1])
                        || args[i + 1].StartsWith("--", StringComparison.Ordinal)
                    )
                    {
                        error = $"'{ExportFlag}' needs a directory.";
                    }
                    else
                    {
                        directory = args[++i];
                    }

                    break;
                case OverwriteFlag:
                    overwrite = true;
                    break;
                default:
                    rest.Add(args[i]);
                    break;
            }

            if (error is not null)
            {
                break;
            }
        }

        hostArgs = [.. rest];
        if (error is null && directory is null && overwrite)
        {
            error = $"'{OverwriteFlag}' works only with '{ExportFlag}'.";
        }

        return error is null && directory is not null ? new ExportCommand(directory, overwrite) : null;
    }

    /// <summary>Runs the export and writes a short summary. Returns the process exit code.</summary>
    internal async Task<int> RunAsync(
        WebApplication app,
        TextWriter output,
        TextWriter errors,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(errors);
        ExportResult result;
        try
        {
            result = await app.ExportForgeCmsAsync(Directory, Overwrite, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            await errors
                .WriteLineAsync($"Export refused: {ex.Message}".AsMemory(), cancellationToken)
                .ConfigureAwait(false);
            return Refused;
        }

        await output
            .WriteLineAsync(
                $"Export finished: {result.Exported.Count} exported, {result.Skipped.Count} skipped, {result.Failed.Count} failed.".AsMemory(),
                cancellationToken
            )
            .ConfigureAwait(false);
        foreach (var skipped in result.Skipped)
        {
            await output.WriteLineAsync($"skipped: {skipped}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        foreach (var failed in result.Failed)
        {
            await output.WriteLineAsync($"failed: {failed}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        return result.Failed.Count == 0 ? Success : Failures;
    }
}
