namespace NetEvolve.ForgeCMS.Robots;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

/// <summary>Finds a <c>robots.txt</c> in the web root of the host, which the web server delivers before the core ever sees the request.</summary>
internal static class RobotsStaticFile
{
    internal const string FileName = "robots.txt";

    /// <summary>Gets the full path of the file, or <see langword="null"/> when there is none (or no web root).</summary>
    internal static string? Find(IServiceProvider provider)
    {
        if (provider.GetService<IWebHostEnvironment>() is not { WebRootPath: { Length: > 0 } web })
        {
            return null;
        }

        var file = Path.Combine(web, FileName);
        return File.Exists(file) ? file : null;
    }

    /// <summary>Gets the path as shown to people: relative to the content root with <c>/</c>, or the full path when it lies elsewhere.</summary>
    internal static string Display(IServiceProvider provider, string file)
    {
        var root = provider.GetService<IHostEnvironment>()?.ContentRootPath;
        var relative = root is { Length: > 0 } ? Path.GetRelativePath(root, file) : file;
        return (relative.StartsWith("..", StringComparison.Ordinal) ? file : relative).Replace('\\', '/');
    }
}
