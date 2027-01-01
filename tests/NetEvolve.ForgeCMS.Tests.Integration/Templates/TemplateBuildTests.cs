namespace NetEvolve.ForgeCMS.Tests.Integration.Templates;

using System.Diagnostics;
using System.Text;

/// <summary>
/// The dotnet new templates, packed into a temporary feed: each one is instantiated, snapshotted, built against that feed and
/// nuget.org, and the site is started and requested. Slow (it packs five projects), therefore one workspace for all tests.
/// </summary>
[NotInParallel("templates")]
[Timeout(2_400_000)]
[ClassDataSource<TemplateWorkspace>(Shared = SharedType.PerTestSession)]
public sealed class TemplateBuildTests(TemplateWorkspace workspace)
{
    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task Template_Instantiates_FileTreeAndProjectMatchSnapshot(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.GenerateAsync(shortName, ct);
        var name = TemplateWorkspace.ProjectName(shortName);
        var project = await File.ReadAllTextAsync(Path.Combine(directory, name + ".csproj"), ct);

        var snapshot = TemplateWorkspace.Tree(directory) + "\n\n=== " + name + ".csproj\n" + workspace.Scrub(project);
        _ = await Verify(snapshot, "txt").UseTextForParameters(shortName);
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task ForgeCmsVersion_DefaultsToThePackVersion_AndCanBeSet(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var name = TemplateWorkspace.ProjectName(shortName);

        var defaulted = await File.ReadAllTextAsync(
            Path.Combine(await workspace.GenerateAsync(shortName, ct), name + ".csproj"),
            ct
        );
        var explicitDirectory = await workspace.GenerateAsync(shortName, "9.8.7", ct);
        var explicitProject = await File.ReadAllTextAsync(
            Path.Combine(explicitDirectory, "Explicit." + name + ".csproj"),
            ct
        );

        _ = await Assert.That(defaulted).Contains($"Version=\"{workspace.Version}\"");
        _ = await Assert.That(defaulted).DoesNotContain("0.0.0-forgecms").And.DoesNotContain("*");
        _ = await Assert.That(explicitProject).Contains("Version=\"9.8.7\"").And.DoesNotContain(workspace.Version);
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task Template_Builds_AgainstTheTemporaryFeed(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();

        var directory = await workspace.BuildAsync(shortName, ct);

        var name = TemplateWorkspace.ProjectName(shortName);
        _ = await Assert
            .That(File.Exists(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll")))
            .IsTrue();
    }

    [Test]
    public async Task Site_Starts_AndServesPagesPostAndForm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.BuildAsync("forgecms-site", ct);
        var dll = Path.Combine(
            directory,
            "bin",
            "Release",
            "net11.0",
            TemplateWorkspace.ProjectName("forgecms-site") + ".dll"
        );

        // Differs from the default of FooterSettings, so the assertions below cannot pass with the defaults alone.
        var configuration = Path.Combine(directory, "content", "forgecms.yaml");
        var yaml = (await File.ReadAllTextAsync(configuration, ct)).Replace(
            "note: Built with ForgeCMS.",
            "note: Synthetic footer note.",
            StringComparison.Ordinal
        );
        await File.WriteAllTextAsync(configuration, yaml, ct);

        using var process = TemplateWorkspace.Start(directory, [dll, "--urls", "http://127.0.0.1:0"]);
        var output = new StringBuilder();
        var listening = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (output)
            {
                _ = output.AppendLine(e.Data);
            }

            var match = TemplateWorkspace.Listening().Match(e.Data);
            if (match.Success)
            {
                _ = listening.TrySetResult(match.Groups["url"].Value);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (output)
                {
                    _ = output.AppendLine(e.Data);
                }
            }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            using var start = CancellationTokenSource.CreateLinkedTokenSource(ct);
            start.CancelAfter(TimeSpan.FromMinutes(1));
            var exited = process.WaitForExitAsync(start.Token);
            var url =
                await Task.WhenAny(listening.Task, exited) == listening.Task
                    ? await listening.Task
                    : throw new InvalidOperationException("The site stopped before it listened:\n" + output);

            using var client = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(30) };
            var home = await client.GetAsync(new Uri("/", UriKind.Relative), ct);
            var homeBody = await home.Content.ReadAsStringAsync(ct);
            var post = await client.GetAsync(new Uri("/posts/hello", UriKind.Relative), ct);
            // A syntax error, then longer than the settings cache, then a page that was not rendered yet.
            await File.WriteAllTextAsync(configuration, yaml + "broken: [unclosed\n", ct);
            await Task.Delay(TimeSpan.FromSeconds(6), ct);
            var contact = await client.GetStringAsync(new Uri("/contact", UriKind.Relative), ct);

            _ = await Assert.That((int)home.StatusCode).IsEqualTo(200);
            _ = await Assert.That(homeBody).Contains("<h1>Welcome</h1>");
            // The footer note proves the settings section, the enricher and the replaced slot together.
            _ = await Assert.That(homeBody).Contains("Synthetic footer note.");
            _ = await Assert.That((int)post.StatusCode).IsEqualTo(200);
            _ = await Assert.That(contact).Contains("id=\"form-contact\"").And.Contains("name=\"Email\"");
            _ = await Assert.That(contact).Contains("Synthetic footer note.");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private void SkipWithoutNetwork()
    {
        if (workspace.Unavailable is { } reason)
        {
            Skip.Test("The template packages are built against nuget.org for the transitive packages. " + reason);
        }
    }
}
