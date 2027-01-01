namespace NetEvolve.ForgeCMS.Tests.Unit.Hosting;

using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NetEvolve.ForgeCMS.Tests.Unit.Build;

// Compiles and starts every complete host example of the Markdown files, so a documented host that does not start fails.
public partial class DocumentedHostTests
{
    private const string Usings = """
        using System;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.Extensions.DependencyInjection;
        using Microsoft.Extensions.Hosting;
        using NetEvolve.ForgeCMS;
        using NetEvolve.ForgeCMS.Admin.Authorization;
        using NetEvolve.ForgeCMS.Admin.Roles;
        using NetEvolve.ForgeCMS.Admin.Shell;
        using NetEvolve.ForgeCMS.FlatFile.Content;
        using NetEvolve.ForgeCMS.Http;
        using NetEvolve.ForgeCMS.Routing;
        using NetEvolve.ForgeCMS.SecurityHeaders;
        using NetEvolve.ForgeCMS.Theme.Standard;
        using NetEvolve.ForgeCMS.Theming;
        using System.IO;

        """;

    [Test]
    [NotInParallel]
    public async Task EveryDocumentedHost_CompilesAndStarts(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = PackSources.FindRepositoryRoot();
        var examples = new List<(string File, string Code)>();
        foreach (var file in Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (("/" + relative).Split('/').Any(s => s is "bin" or "obj" or "node_modules" or ".claude"))
            {
                continue;
            }

            var text = await File.ReadAllTextAsync(file, cancellationToken);
            examples.AddRange(
                CSharpBlock()
                    .Matches(text)
                    .Select(m => m.Groups["code"].Value)
                    .Where(c => c.Contains("WebApplication.CreateBuilder(", StringComparison.Ordinal))
                    .Where(c => c.Contains("app.Run();", StringComparison.Ordinal))
                    .Select(c => (relative, c))
            );
        }

        _ = await Assert
            .That(examples.Select(e => e.File).Distinct())
            .Contains("README.md")
            .And.Contains("docs/host-api.md")
            .And.Contains("src/NetEvolve.ForgeCMS/README.md")
            .And.Contains("src/NetEvolve.ForgeCMS.Admin/README.md");

        _ = await Assert.That(examples.Count(e => e.File == "README.md")).IsEqualTo(2);

        var failures = new List<string>();
        foreach (var (file, code) in examples)
        {
            if (await StartAsync(code, cancellationToken) is { } failure)
            {
                failures.Add($"{file}: {failure}");
            }
        }

        _ = await Assert.That(failures).IsEmpty();
    }

    // Runs the example as a program, with start and stop in place of app.Run(). Returns null when it started.
    private static async Task<string?> StartAsync(string code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var name = "DocumentedHost" + Guid.NewGuid().ToString("N");
        var work = Path.Combine(Path.GetTempPath(), name);
        var manifest = Path.Combine(AppContext.BaseDirectory, name + ".staticwebassets.endpoints.json");
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(work, "content"));
            await File.WriteAllTextAsync(
                Path.Combine(work, "content", "forgecms.yaml"),
                "site:\n  title: Example\n  baseUrl: https://example.org\n  language: en\n",
                cancellationToken
            );
            // MapStaticAssets() needs the manifest that a web project's build writes for its application name.
            await File.WriteAllTextAsync(
                manifest,
                """{"Version":1,"ManifestType":"Publish","Endpoints":[]}""",
                cancellationToken
            );

            // The temporary directory of the example is redirected, so a test run leaves nothing behind.
            var program = code.Replace("Path.GetTempPath()", $"@\"{work}-temp\"", StringComparison.Ordinal)
                .Replace(
                    "app.Run();",
                    "await app.StartAsync(); await app.StopAsync(); await app.DisposeAsync();",
                    StringComparison.Ordinal
                );
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
                .Split(Path.PathSeparator)
                .Select(p => MetadataReference.CreateFromFile(p));
            var compilation = CSharpCompilation.Create(
                name,
                [CSharpSyntaxTree.ParseText(Usings + program, cancellationToken: cancellationToken)],
                references,
                new CSharpCompilationOptions(OutputKind.ConsoleApplication)
            );
            using var binary = new MemoryStream();
            var result = compilation.Emit(binary, cancellationToken: cancellationToken);
            if (!result.Success)
            {
                return string.Join("; ", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
            }

            string[] args = ["--contentRoot", work, "--applicationName", name, "--urls", "http://127.0.0.1:0"];
            _ = Assembly.Load(binary.ToArray()).EntryPoint!.Invoke(null, [args]);
            return null;
        }
        catch (TargetInvocationException ex)
        {
            return ex.InnerException!.Message;
        }
        finally
        {
            File.Delete(manifest);
            foreach (var directory in new[] { work, work + "-temp" })
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
        }
    }

    [GeneratedRegex("^```csharp\r?\n(?<code>.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex CSharpBlock();
}
