namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using System.Reflection;
using System.Reflection.Emit;
using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Tests.Unit.Templates;

public class PluginRulesTests
{
    private static ForgePluginBuilder Builder(Type pluginType, string name = "sample") =>
        new(new ForgePluginRegistration(pluginType, name));

    [Test]
    [Arguments("a", true)]
    [Arguments("widgets", true)]
    [Arguments("my-plugin-2", true)]
    [Arguments("abcdefghijklmnopqrstuvwxyz012345", true)] // 32 characters
    [Arguments("abcdefghijklmnopqrstuvwxyz0123456", false)] // 33 characters
    [Arguments("", false)]
    [Arguments("Upper", false)]
    [Arguments("1abc", false)]
    [Arguments("-abc", false)]
    [Arguments("a_b", false)]
    [Arguments("a b", false)]
    [Arguments("a.b", false)]
    [Arguments("a/b", false)]
    [Arguments("a\n", false)]
    [Arguments("\u00e4bc", false)]
    [Arguments("a\u212a", false)] // Kelvin sign
    public async Task Name_IsCheckedAgainstThePattern(string name, bool valid) =>
        _ = await Assert.That(ForgePluginRules.IsValidName(name)).IsEqualTo(valid);

    [Test]
    public async Task Name_Null_IsInvalid() => _ = await Assert.That(ForgePluginRules.IsValidName(null)).IsFalse();

    [Test]
    [Arguments("https://giscus.app", "https://giscus.app")]
    [Arguments("https://Giscus.App", "https://giscus.app")]
    [Arguments("https://cdn.example.org:8443", "https://cdn.example.org:8443")]
    [Arguments("https://cdn.example.org:443", "https://cdn.example.org")]
    [Arguments("https://xn--bcher-kva.example", "https://xn--bcher-kva.example")]
    [Arguments("https://a-b.c-d.example", "https://a-b.c-d.example")]
    [Arguments("https://localhost", "https://localhost")]
    public async Task Origin_Exact_IsAcceptedAndNormalized(string source, string expected) =>
        _ = await Assert.That(ForgePluginRules.NormalizeOrigin(source)).IsEqualTo(expected);

    [Test]
    // keywords and non-origin tokens
    [Arguments("'unsafe-inline'")]
    [Arguments("'self'")]
    [Arguments("'unsafe-eval'")]
    [Arguments("'strict-dynamic'")]
    [Arguments("'nonce-abc'")]
    [Arguments("*")]
    [Arguments("")]
    [Arguments(" ")]
    // wildcards
    [Arguments("https://*.example.org")]
    [Arguments("https://*")]
    [Arguments("https://example.*")]
    [Arguments("*.example.org")]
    // schemes
    [Arguments("http://example.org")]
    [Arguments("HTTP://example.org")]
    [Arguments("data:")]
    [Arguments("data:image/png;base64,AAAA")]
    [Arguments("blob:")]
    [Arguments("https:")]
    [Arguments("wss://example.org")]
    [Arguments("ftp://example.org")]
    [Arguments("javascript:alert(1)")]
    [Arguments("//example.org")]
    [Arguments("example.org")]
    // paths, queries, fragments, user info
    [Arguments("https://example.org/")]
    [Arguments("https://example.org/path")]
    [Arguments("https://example.org/path/")]
    [Arguments("https://example.org?x=1")]
    [Arguments("https://example.org#x")]
    [Arguments("https://user@example.org")]
    [Arguments("https://user:pw@example.org")]
    [Arguments("https://example.org\\evil.test")]
    [Arguments("https://example.org@evil.test")]
    // IP addresses in every notation
    [Arguments("https://127.0.0.1")]
    [Arguments("https://10.0.0.1:8443")]
    [Arguments("https://192.168.1.1")]
    [Arguments("https://0.0.0.0")]
    [Arguments("https://2130706433")] // decimal
    [Arguments("https://0x7f000001")] // hex
    [Arguments("https://0x7f.0.0.1")] // hex octet
    [Arguments("https://017700000001")] // octal
    [Arguments("https://0177.0.0.1")] // octal octet
    [Arguments("https://127.1")] // short form
    [Arguments("https://1.2.3")]
    [Arguments("https://[::1]")]
    [Arguments("https://[::ffff:127.0.0.1]")]
    [Arguments("https://[2001:db8::1]:8443")]
    [Arguments("https://::1")]
    // host and port malformations
    [Arguments("https://")]
    [Arguments("https://.example.org")]
    [Arguments("https://example..org")]
    [Arguments("https://example.org.")]
    [Arguments("https://-example.org")]
    [Arguments("https://example-.org")]
    [Arguments("https://exa_mple.org")]
    [Arguments("https://exa mple.org")]
    [Arguments("https://example.org ")]
    [Arguments(" https://example.org")]
    [Arguments("https://example.org\n")]
    [Arguments("https://example.org\r\nSet-Cookie: x=1")]
    [Arguments("https://example.org;")]
    [Arguments("https://example.org, https://evil.test")]
    [Arguments("https://example.org https://evil.test")]
    [Arguments("https://b\u00fccher.example")] // not punycode
    [Arguments("https://\u212a.example")]
    [Arguments("https://example.org:")]
    [Arguments("https://example.org:0")]
    [Arguments("https://example.org:00443")]
    [Arguments("https://example.org:65536")]
    [Arguments("https://example.org:99999")]
    [Arguments("https://example.org:-1")]
    [Arguments("https://example.org:abc")]
    public async Task Origin_Hostile_IsRejected(string source) =>
        _ = await Assert.That(ForgePluginRules.NormalizeOrigin(source)).IsNull();

    [Test]
    public async Task Origin_LabelOf64Characters_IsRejected()
    {
        var label = new string('a', 64);

        _ = await Assert.That(ForgePluginRules.NormalizeOrigin($"https://{label}.example")).IsNull();
        _ = await Assert.That(ForgePluginRules.NormalizeOrigin($"https://{new string('a', 63)}.example")).IsNotNull();
    }

    [Test]
    public async Task Origin_HostOver253Characters_IsRejected()
    {
        var host = string.Join('.', Enumerable.Repeat(new string('a', 50), 5)) + ".example"; // 5*51 + 7 = 262

        _ = await Assert.That(ForgePluginRules.NormalizeOrigin($"https://{host}")).IsNull();
    }

    [Test]
    public async Task Builder_RejectsEveryDirectiveOutsideTheAllowedSix()
    {
        var builder = Builder(typeof(SamplePlugin));

        _ = await Assert
            .That(() =>
                builder.AddContentSecurityPolicySource((ForgeContentSecurityPolicyDirective)99, "https://a.example")
            )
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(Enum.GetValues<ForgeContentSecurityPolicyDirective>())
            .IsEquivalentTo([
                ForgeContentSecurityPolicyDirective.ImageSource,
                ForgeContentSecurityPolicyDirective.FontSource,
                ForgeContentSecurityPolicyDirective.MediaSource,
                ForgeContentSecurityPolicyDirective.ConnectSource,
                ForgeContentSecurityPolicyDirective.FrameSource,
                ForgeContentSecurityPolicyDirective.ScriptSource,
            ]);
    }

    [Test]
    public async Task Builder_Source_Rejected_ThrowsArgumentException()
    {
        var builder = Builder(typeof(SamplePlugin));

        _ = await Assert
            .That(() => builder.AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.ImageSource, "*"))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => builder.AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.ImageSource, null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Builder_Source_Twice_IsKeptOnce()
    {
        var registration = new ForgePluginRegistration(typeof(SamplePlugin), "sample");
        var builder = new ForgePluginBuilder(registration);

        _ = builder
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.FontSource, "https://f.example")
            .AddContentSecurityPolicySource(ForgeContentSecurityPolicyDirective.FontSource, "https://F.example:443");

        _ = await Assert.That(registration.ContentSecurityPolicySources.Count).IsEqualTo(1);
    }

    [Test]
    [Arguments("/plugins/sample", true)]
    [Arguments("/plugins/sample/overview", true)]
    [Arguments("/plugins/sample/a-b_c/d", true)]
    [Arguments("/plugins/samples", false)]
    [Arguments("/plugins/sample/", false)]
    [Arguments("/plugins/other/x", false)]
    [Arguments("/plugins/Sample/x", false)]
    [Arguments("/Plugins/sample/x", false)]
    [Arguments("/plugins/sample//x", false)]
    [Arguments("/plugins/sample/../../content", false)]
    [Arguments("/plugins/sample/x?y=1", false)]
    [Arguments("/plugins/sample/x#y", false)]
    [Arguments("/plugins/sample/x y", false)]
    [Arguments("/plugins/sample/{id}", false)]
    [Arguments("plugins/sample/x", false)]
    [Arguments("/", false)]
    [Arguments("/content/edit", false)]
    [Arguments("//evil.test/plugins/sample", false)]
    [Arguments("https://evil.test/plugins/sample", false)]
    [Arguments("javascript:alert(1)", false)]
    [Arguments("/plugins/sample/x\n", false)]
    public async Task NavigationPath_MustBeBelowThePluginPrefix(string path, bool valid) =>
        _ = await Assert.That(ForgePluginRules.IsValidNavigationPath("sample", path)).IsEqualTo(valid);

    [Test]
    public async Task NavigationPath_Over128Characters_IsRejected() =>
        _ = await Assert
            .That(ForgePluginRules.IsValidNavigationPath("sample", "/plugins/sample/" + new string('a', 113)))
            .IsFalse();

    [Test]
    [Arguments("Overview", true)]
    [Arguments("<b>Bold</b>", true)]
    [Arguments("", false)]
    [Arguments("tab\there", false)]
    [Arguments("line\nbreak", false)]
    public async Task NavigationTitle_IsCheckedForLengthAndControlCharacters(string title, bool valid) =>
        _ = await Assert.That(ForgePluginRules.IsValidNavigationTitle(title)).IsEqualTo(valid);

    [Test]
    public async Task NavigationTitle_Over64Characters_IsRejected() =>
        _ = await Assert.That(ForgePluginRules.IsValidNavigationTitle(new string('a', 65))).IsFalse();

    [Test]
    public async Task Builder_NavigationItem_Rejected_Throws()
    {
        var builder = Builder(typeof(SamplePlugin));

        _ = await Assert.That(() => builder.AddAdminNavigationItem("x", "/content")).Throws<ArgumentException>();
        _ = await Assert
            .That(() => builder.AddAdminNavigationItem("", "/plugins/sample/x"))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Builder_RequiredSlot_IsRejected()
    {
        var builder = Builder(typeof(SamplePlugin));

        var ex = Assert.Throws<ArgumentException>(() =>
            builder.UseTemplate<NetEvolve.ForgeCMS.Abstractions.Templates.PostCard, DefaultCard>()
        );

        _ = await Assert.That(ex.Message).Contains("own assembly or optional");
    }

    [Test]
    public async Task Builder_OptionalSlot_OwnSlot_AreAllowed()
    {
        var registration = new ForgePluginRegistration(typeof(SamplePlugin), "sample");
        var builder = new ForgePluginBuilder(registration);

        _ = builder
            .UseTemplate<NetEvolve.ForgeCMS.Abstractions.Templates.Comments, PluginComments>()
            .UseTemplate<WidgetPanel, WidgetPanelComponent>();

        _ = await Assert.That(registration.Templates.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Builder_SlotTwice_IsRejected()
    {
        var builder = Builder(typeof(SamplePlugin));
        _ = builder.UseTemplate<WidgetPanel, WidgetPanelComponent>();

        _ = await Assert
            .That(() => builder.UseTemplate<WidgetPanel, WidgetPanelComponent>())
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Builder_Directive_RejectsBadNamesNonDirectiveSlotsAndDuplicates()
    {
        var builder = Builder(typeof(SamplePlugin));

        _ = await Assert
            .That(() => builder.AddDirective<WidgetStamp, WidgetStampComponent>("bad name"))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => builder.AddDirective<WidgetStamp, WidgetStampComponent>(""))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => builder.AddDirective<WidgetPanel, WidgetPanelComponent>("panel"))
            .Throws<ArgumentException>();

        _ = builder.AddDirective<WidgetStamp, WidgetStampComponent>("stamp");
        _ = await Assert
            .That(() => builder.AddDirective<OtherStamp, OtherStampComponent>("stamp"))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Builder_HeadContribution_Twice_IsKeptOnce()
    {
        var registration = new ForgePluginRegistration(typeof(SamplePlugin), "sample");
        var builder = new ForgePluginBuilder(registration);

        _ = builder.AddHeadContribution<MetaHead>().AddHeadContribution<MetaHead>();

        _ = await Assert.That(registration.HeadContributions.Count).IsEqualTo(1);
    }

    private static AssemblyBuilder AssemblyWithRoutes(params string[] templates)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName("Synthetic.Pages." + Guid.NewGuid().ToString("N")),
            AssemblyBuilderAccess.RunAndCollect
        );
        var module = assembly.DefineDynamicModule("m");
        var ctor = typeof(RouteAttribute).GetConstructor([typeof(string)])!;
        for (var i = 0; i < templates.Length; i++)
        {
            var type = module.DefineType(
                $"Page{i}",
                TypeAttributes.Public | TypeAttributes.Class,
                typeof(ComponentBase)
            );
            type.SetCustomAttribute(new CustomAttributeBuilder(ctor, [templates[i]]));
            _ = type.CreateType();
        }

        return assembly;
    }

    [Test]
    public async Task Routes_BelowThePrefix_AreAccepted()
    {
        var assembly = AssemblyWithRoutes("/plugins/sample", "/plugins/sample/a/{id:int}", "plugins/sample/b");

        _ = await Assert.That(ForgePluginRules.RoutesOutsidePrefix(assembly, "sample")).IsEmpty();
    }

    [Test]
    [Arguments("/")]
    [Arguments("/content/edit")]
    [Arguments("/plugins/samples")]
    [Arguments("/plugins/other")]
    [Arguments("/plugins/Sample")]
    [Arguments("/Plugins/sample")]
    [Arguments("/plugins")]
    [Arguments("/{*rest}")]
    [Arguments("/{area}/sample")]
    [Arguments("/plugins/{name}")]
    [Arguments("/admin/plugins/sample")]
    public async Task Routes_OutsideThePrefix_AreReported(string template)
    {
        var assembly = AssemblyWithRoutes("/plugins/sample/ok", template);

        var outside = ForgePluginRules.RoutesOutsidePrefix(assembly, "sample");

        _ = await Assert.That(outside).IsEquivalentTo([template]);
    }
}
