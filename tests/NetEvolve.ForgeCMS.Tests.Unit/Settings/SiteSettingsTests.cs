namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public class SiteSettingsTests
{
    private sealed class SectionsProvider(IReadOnlyDictionary<string, object?> sections) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new("Synthetic site", new Uri("https://example.test/"), [], sections);
    }

    private sealed class Other
    {
        public string Name { get; set; } = "";
    }

    private static ServiceProvider Build(
        IReadOnlyDictionary<string, object?>? sections = null,
        Action<NetEvolve.ForgeCMS.Abstractions.Hosting.IForgeCmsBuilder>? register = null
    )
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<ISiteConfigurationProvider>(
            sections is null ? new FakeSiteConfigurationProvider() : new SectionsProvider(sections)
        );
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.AddSiteSettings<SampleSettings>("sample");
        register?.Invoke(builder);
        return services.BuildServiceProvider();
    }

    private static Dictionary<string, string?> Input(
        string title = "Hello",
        string count = "4",
        string enabled = "false",
        string mode = "Slow"
    ) =>
        new()
        {
            ["Title"] = title,
            ["Count"] = count,
            ["Enabled"] = enabled,
            ["Mode"] = mode,
        };

    [Test]
    public async Task Save_InvalidAttributes_RejectedWithFieldMessages_AndNothingStored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = Build();
        var settings = provider.GetRequiredService<ISiteSettings>();

        var result = await settings.SaveAsync("sample", Input(title: "", count: "99"), ct);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Errors.ContainsKey("Title")).IsTrue();
        _ = await Assert.That(result.Errors.ContainsKey("Count")).IsTrue();
        _ = await Assert.That(result.Errors["Count"][0]).Contains("between 1 and 10");
        _ = await Assert.That(await provider.GetRequiredService<ISiteSettingsStore>().ReadAsync("sample", ct)).IsNull();
    }

    [Test]
    public async Task Save_UnparsableNumber_RejectedWithFieldMessage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = Build();

        var result = await provider.GetRequiredService<ISiteSettings>().SaveAsync("sample", Input(count: "abc"), ct);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Errors["Count"][0]).Contains("abc");
    }

    [Test]
    public async Task Save_ValidatableObjectMessage_ReportedForItsMember(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = Build();

        var result = await provider
            .GetRequiredService<ISiteSettings>()
            .SaveAsync("sample", Input(count: "8", enabled: "true"), ct);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Errors["Enabled"][0]).IsEqualTo("Enabled settings allow at most 5 items.");
    }

    [Test]
    public async Task Save_Valid_StoresValues_AndGetReturnsTypedSettings(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = Build();
        var settings = provider.GetRequiredService<ISiteSettings>();

        var result = await settings.SaveAsync("sample", Input(), ct);
        var typed = await settings.GetAsync<SampleSettings>(ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        _ = await Assert.That(typed.Title).IsEqualTo("Hello");
        _ = await Assert.That(typed.Count).IsEqualTo(4);
        _ = await Assert.That(typed.Mode).IsEqualTo(SampleMode.Slow);
    }

    [Test]
    public async Task Get_WithoutStoredValues_BindsTheConfigurationSection_CaseAndSeparatorInsensitive(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();

        var section = new Dictionary<string, object?>
        {
            ["title"] = "From yaml",
            ["count"] = "5",
            ["enabled"] = "true",
        };
        using var provider = Build(new Dictionary<string, object?> { ["sample"] = section });

        var typed = await provider.GetRequiredService<ISiteSettings>().GetAsync<SampleSettings>(ct);

        _ = await Assert.That(typed.Title).IsEqualTo("From yaml");
        _ = await Assert.That(typed.Count).IsEqualTo(5);
        _ = await Assert.That(typed.Enabled).IsTrue();
    }

    [Test]
    public async Task Get_InvalidValues_ThrowsInvalidOperation()
    {
        var section = new Dictionary<string, object?> { ["title"] = "", ["count"] = "7" };
        using var provider = Build(new Dictionary<string, object?> { ["sample"] = section });

        _ = await Assert
            .That(async () => await provider.GetRequiredService<ISiteSettings>().GetAsync<SampleSettings>())
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Get_UnregisteredType_ThrowsInvalidOperation()
    {
        using var provider = Build();

        _ = await Assert
            .That(async () => await provider.GetRequiredService<ISiteSettings>().GetAsync<Other>())
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Save_KeepsUnknownKeysOfTheSection_AndLeavesOtherSectionsAlone(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var sample = new Dictionary<string, object?> { ["title"] = "Old", ["legacy"] = "keep me" };
        var sections = new Dictionary<string, object?> { ["sample"] = sample, ["unrelated"] = "untouched" };
        using var provider = Build(sections);
        var store = provider.GetRequiredService<ISiteSettingsStore>();

        var result = await provider.GetRequiredService<ISiteSettings>().SaveAsync("sample", Input(), ct);
        var stored = await store.ReadAsync("sample", ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        _ = await Assert.That(stored!["legacy"]).IsEqualTo("keep me");
        _ = await Assert.That(stored["title"]).IsEqualTo("Hello");
        _ = await Assert.That(await store.ReadAsync("unrelated", ct)).IsNull();
        _ = await Assert
            .That(provider.GetRequiredService<ISiteConfigurationProvider>().Current.Sections["unrelated"])
            .IsEqualTo("untouched");
    }

    [Test]
    public async Task GetFields_ListsEditableFieldsWithKindsLabelsAndValues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = Build();

        var fields = await provider.GetRequiredService<ISiteSettings>().GetFieldsAsync("sample", ct);

        _ = await Assert.That(fields).IsNotNull();
        _ = await Assert.That(fields!.Select(f => f.Name)).IsEquivalentTo(["Title", "Count", "Enabled", "Mode"]);
        _ = await Assert.That(fields.Single(f => f.Name == "Title").Label).IsEqualTo("Site label");
        _ = await Assert.That(fields.Single(f => f.Name == "Count").Kind).IsEqualTo(SettingsFieldKind.Number);
        _ = await Assert.That(fields.Single(f => f.Name == "Enabled").Kind).IsEqualTo(SettingsFieldKind.Boolean);
        _ = await Assert.That(fields.Single(f => f.Name == "Count").Value).IsEqualTo("3");
    }

    [Test]
    public async Task GetFields_UnknownSection_ReturnsNull(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = Build();

        _ = await Assert.That(await provider.GetRequiredService<ISiteSettings>().GetFieldsAsync("nope", ct)).IsNull();
    }

    [Test]
    public async Task Save_UnknownSection_Throws()
    {
        using var provider = Build();

        _ = await Assert
            .That(async () => await provider.GetRequiredService<ISiteSettings>().SaveAsync("nope", Input()))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task AddSiteSettings_SameSectionOtherType_Throws_SameTypeIsIdempotent()
    {
        var services = new ServiceCollection();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.AddSiteSettings<SampleSettings>("sample");
        _ = builder.AddSiteSettings<SampleSettings>("sample");

        _ = await Assert.That(() => builder.AddSiteSettings<Other>("sample")).Throws<ArgumentException>();
        _ = await Assert.That(services.Count(d => d.ServiceType == typeof(SiteSettingsRegistration))).IsEqualTo(1);
    }

    private static ServiceProvider BuildMixed(IReadOnlyDictionary<string, object?>? sections = null) =>
        Build(sections, b => _ = b.AddSiteSettings<MixedSettings>("mixed"));

    [Test]
    public async Task Save_EmptyValues_StoreNullForNullable_AndKeepDefaultsOtherwise(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = BuildMixed();
        var settings = provider.GetRequiredService<ISiteSettings>();
        var input = new Dictionary<string, string?>
        {
            ["Limit"] = " ",
            ["Ratio"] = "",
            ["Note"] = null,
        };

        var result = await settings.SaveAsync("mixed", input, ct);
        var typed = await settings.GetAsync<MixedSettings>(ct);

        _ = await Assert.That(result.IsValid).IsTrue();
        _ = await Assert.That(typed.Limit).IsNull();
        _ = await Assert.That(typed.Ratio).IsEqualTo(1.5m);
        _ = await Assert.That(typed.Note).IsNull();
    }

    [Test]
    public async Task Save_InvalidEnumBooleanAndOverflow_ReportedPerField(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = BuildMixed();
        var input = new Dictionary<string, string?>
        {
            ["Kind"] = "Nope",
            ["Flag"] = "maybe",
            ["Small"] = "999",
            ["Ratio"] = "x",
        };

        var result = await provider.GetRequiredService<ISiteSettings>().SaveAsync("mixed", input, ct);

        _ = await Assert.That(result.Errors.Keys).IsEquivalentTo(["Kind", "Flag", "Small", "Ratio"]);
    }

    [Test]
    public async Task Save_SectionRuleWithoutMember_ReportedUnderTheSectionKey(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        using var provider = BuildMixed();
        var input = new Dictionary<string, string?> { ["Note"] = "bad" };

        var result = await provider.GetRequiredService<ISiteSettings>().SaveAsync("mixed", input, ct);

        _ = await Assert.That(result.Errors[SettingsValidationResult.SectionKey][0]).Contains("section rule");
    }

    [Test]
    public async Task Save_Enum_IsStoredAsName_AndKeyCaseOfTheStoredSectionIsKept(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var section = new Dictionary<string, object?> { ["kind"] = "Fast" };
        using var provider = BuildMixed(new Dictionary<string, object?> { ["mixed"] = section });
        var input = new Dictionary<string, string?> { ["Kind"] = "slow", ["Limit"] = "7" };

        _ = await provider.GetRequiredService<ISiteSettings>().SaveAsync("mixed", input, ct);
        var stored = await provider.GetRequiredService<ISiteSettingsStore>().ReadAsync("mixed", ct);

        _ = await Assert.That(stored!["kind"]).IsEqualTo("Slow");
        _ = await Assert.That(stored["Limit"]).IsEqualTo(7);
    }

    [Test]
    public async Task UntypedSection_WithListValue_IsBoundAsFields_ButRejectedAsTypedSettings(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var section = new System.Collections.Hashtable
        {
            ["Note"] = new Uri("https://example.test/"),
            ["Limit"] = 12,
            ["Ratio"] = 2.5,
            ["Flag"] = true,
            [5] = "ignored",
        };
        using var provider = BuildMixed(new Dictionary<string, object?> { ["mixed"] = section });
        var settings = provider.GetRequiredService<ISiteSettings>();

        var typed = await settings.GetAsync<MixedSettings>(ct);
        var fields = await settings.GetFieldsAsync("mixed", ct);

        _ = await Assert.That(typed.Limit).IsEqualTo(12);
        _ = await Assert.That(typed.Ratio).IsEqualTo(2.5m);
        _ = await Assert.That(typed.Flag).IsTrue();
        _ = await Assert.That(typed.Note).IsEqualTo("https://example.test/");
        _ = await Assert
            .That(fields!.Select(f => f.Name))
            .IsEquivalentTo(["Limit", "Ratio", "Small", "Flag", "Kind", "Note"]);

        var broken = new Dictionary<string, object?> { ["Note"] = new[] { "a", "b" }, ["Flag"] = "True" };
        using var other = BuildMixed(new Dictionary<string, object?> { ["mixed"] = broken });
        var otherSettings = other.GetRequiredService<ISiteSettings>();
        var otherFields = await otherSettings.GetFieldsAsync("mixed", ct);

        _ = await Assert.That(otherFields!.Single(f => f.Name == "Flag").Value).IsEqualTo("true");
        _ = await Assert.That(otherFields.Single(f => f.Name == "Note").Value).IsEqualTo(string.Empty);
        _ = await Assert
            .That(async () => await otherSettings.GetAsync<MixedSettings>(ct))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Calls_WithCancelledTokenOrNullArguments_Throw()
    {
        using var provider = Build();
        var settings = provider.GetRequiredService<ISiteSettings>();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await settings.GetAsync<SampleSettings>(cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await settings.GetFieldsAsync("sample", cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await settings.SaveAsync("sample", Input(), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert.That(async () => await settings.GetFieldsAsync(null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(async () => await settings.SaveAsync("sample", null!)).Throws<ArgumentNullException>();
        _ = await Assert.That(async () => await settings.SaveAsync(null!, Input())).Throws<ArgumentNullException>();
    }
}
