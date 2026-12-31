namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;

/// <summary>A synthetic content root in a temporary directory plus the store registered through <c>AddFlatFileStore</c>.</summary>
internal sealed class FlatFileFixture : IDisposable
{
    public const string Config = """
        site:
          title: Test Site
          baseUrl: https://example.org
        collections:
          - name: docs
            folder: docs
            urlPattern: /docs/{path}
            defaultSlot: PageLayout
          - name: blog
            folder: blog
            urlPattern: /blog/{slug}
            defaultSlot: PostLayout
        """;

    private readonly CollectingLoggerProvider _logs = new();
    private ServiceProvider? _services;

    public FlatFileFixture(string config = Config)
    {
        Root = Directory.CreateTempSubdirectory("forgecms-it-").FullName;
        File.WriteAllText(Path.Combine(Root, "forgecms.yaml"), config);
    }

    public string Root { get; }

    /// <summary>The reserved prefixes the core would register after validating the host's options; <see langword="null"/> registers none.</summary>
    public ReservedPrefixSet? Reserved { get; set; }

    /// <summary>Runs on the builder before the store is registered, for example to register content types.</summary>
    public Action<IForgeCmsBuilder>? Configure { get; set; }

    public IEnumerable<string> Warnings => _logs.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message);

    public FlatFileContentStore Store => (FlatFileContentStore)Services.GetRequiredService<IContentStore>();

    public ServiceProvider Services => _services ??= Build();

    public void Write(string relativePath, string text)
    {
        var full = Path.Combine(Root, relativePath);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    public string Read(string relativePath) => File.ReadAllText(Path.Combine(Root, relativePath));

    public static bool TryLink(string link, string target, bool directory)
    {
        try
        {
            _ = directory ? Directory.CreateSymbolicLink(link, target) : File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _services?.Dispose();
        _logs.Dispose();
        // Links are removed first so a recursive delete never follows them.
        foreach (var entry in new DirectoryInfo(Root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            if (entry.LinkTarget is not null)
            {
                entry.Delete();
            }
        }

        Directory.Delete(Root, recursive: true);
    }

    private ServiceProvider Build()
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = services.AddLogging(b => b.AddProvider(_logs));
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        if (Reserved is not null)
        {
            _ = services.AddSingleton(Reserved);
        }

        Configure?.Invoke(builder);
        _ = builder.AddFlatFileStore(o => o.ContentRoot = Root);
        return services.BuildServiceProvider();
    }
}
