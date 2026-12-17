namespace NetEvolve.ForgeCMS.FlatFile.Content;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

/// <summary>Startup validation of <see cref="FlatFileOptions"/>: the root exists and is readable.</summary>
internal sealed class FlatFileOptionsValidator(IServiceProvider services) : IValidateOptions<FlatFileOptions>
{
    /// <summary>Resolves the configured root: absolute paths stay, relative ones start at the application content root.</summary>
    public static string ResolveRoot(FlatFileOptions options, IServiceProvider services) =>
        Path.GetFullPath(
            options.ContentRoot,
            (services.GetService(typeof(IHostEnvironment)) as IHostEnvironment)?.ContentRootPath
                ?? AppContext.BaseDirectory
        );

    public ValidateOptionsResult Validate(string? name, FlatFileOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ContentRoot))
        {
            failures.Add("ContentRoot must not be empty.");
        }
        else
        {
            var root = ResolveRoot(options, services);
            if (!Directory.Exists(root))
            {
                failures.Add($"The content root '{root}' does not exist.");
            }
            else if (!IsReadable(root))
            {
                failures.Add($"The content root '{root}' is not readable.");
            }
        }

        if (options.MaxDegreeOfParallelism < 1)
        {
            failures.Add("MaxDegreeOfParallelism must be at least 1.");
        }

        if (options.WatchDebounce < TimeSpan.Zero)
        {
            failures.Add("WatchDebounce must not be negative.");
        }

        if (options.MaxAssetBytes < 1)
        {
            failures.Add("MaxAssetBytes must be at least 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsReadable(string root)
    {
        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(root).GetEnumerator();
            _ = entries.MoveNext();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
