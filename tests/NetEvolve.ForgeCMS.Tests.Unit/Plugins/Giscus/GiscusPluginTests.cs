namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Giscus;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.ThemeDefault;

public class GiscusPluginTests
{
    private static void Valid(GiscusOptions o)
    {
        o.Repo = "example-org/example-repo";
        o.RepoId = "R_example";
        o.Category = "Announcements";
        o.CategoryId = "DIC_example";
    }

    private static ForgeCmsBuilder Builder() => new(new ServiceCollection());

    [Test]
    public async Task Registration_RegistersBothSlotsAndExactlyTheTwoOrigins()
    {
        var registration = new ForgePluginRegistration(typeof(GiscusPlugin), "giscus");
        new GiscusPlugin().Configure(new ForgePluginBuilder(registration));

        _ = await Assert
            .That(registration.ContentSecurityPolicySources.Select(s => (s.Directive, s.Source)).ToArray())
            .IsEquivalentTo([
                (ForgeContentSecurityPolicyDirective.ScriptSource, "https://giscus.app"),
                (ForgeContentSecurityPolicyDirective.FrameSource, "https://giscus.app"),
            ]);
        _ = await Assert.That(registration.Templates.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments(nameof(GiscusOptions.Repo))]
    [Arguments(nameof(GiscusOptions.RepoId))]
    [Arguments(nameof(GiscusOptions.Category))]
    [Arguments(nameof(GiscusOptions.CategoryId))]
    public async Task MissingRequiredOption_Throws(string missing) =>
        await Assert
            .That(() =>
                Builder()
                    .AddGiscus(o =>
                    {
                        Valid(o);
                        typeof(GiscusOptions).GetProperty(missing)!.SetValue(o, " ");
                    })
            )
            .Throws<ArgumentException>();

    [Test]
    [Arguments("Repo", "no-slash")]
    [Arguments("Mapping", "number")]
    [Arguments("InputPosition", "left")]
    [Arguments("Theme", "https://example.test/x.css")]
    public async Task InvalidOption_Throws(string name, string value) =>
        await Assert
            .That(() =>
                Builder()
                    .AddGiscus(o =>
                    {
                        Valid(o);
                        typeof(GiscusOptions).GetProperty(name)!.SetValue(o, value);
                    })
            )
            .Throws<ArgumentException>();

    [Test]
    [Arguments("/relative", UriKind.Relative)]
    [Arguments("ftp://example.test/p", UriKind.Absolute)]
    public async Task InvalidPrivacyPolicyUrl_Throws(string value, UriKind kind) =>
        await Assert
            .That(() =>
                Builder()
                    .AddGiscus(o =>
                    {
                        Valid(o);
                        o.PrivacyPolicyUrl = new Uri(value, kind);
                    })
            )
            .Throws<ArgumentException>();

    [Test]
    public async Task Defaults_AreAsDecided()
    {
        var options = new GiscusOptions();

        _ = await Assert.That(options.Mapping).IsEqualTo("pathname");
        _ = await Assert.That(options.ReactionsEnabled).IsTrue();
        _ = await Assert.That(options.InputPosition).IsEqualTo("bottom");
        _ = await Assert.That(options.Theme).IsEqualTo("preferred_color_scheme");
        _ = await Assert
            .That(options.PrivacyPolicyUrl.AbsoluteUri)
            .IsEqualTo("https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement");
    }

    [Test]
    public async Task Loader_StoresNothing_AndNamesGiscusOnlyAfterTheClick(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var js = await File.ReadAllTextAsync(LoaderFile(), ct);

        _ = await Assert
            .That(js)
            .DoesNotContain("localStorage")
            .And.DoesNotContain("sessionStorage")
            .And.DoesNotContain("cookie");
        _ = await Assert.That(js).Contains("addEventListener('click'");
        _ = await Assert.That(js).Contains("https://giscus.app/client.js");
    }

    internal static string LoaderFile()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeCMS.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(
            dir!.FullName,
            "src",
            "NetEvolve.ForgeCMS.Plugins.Comments.Giscus",
            "wwwroot",
            "giscus-loader.js"
        );
    }
}
