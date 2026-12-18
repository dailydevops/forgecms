namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Templates;

using NetEvolve.ForgeCMS.Abstractions.Templates;

public class ConsentPlaceholderModelTests
{
    private static readonly Uri Loader = new("/plugins/embed/loader.js", UriKind.Relative);

    private static ConsentPlaceholderModel Create(
        string id = "embed",
        Uri? loader = null,
        IReadOnlyDictionary<string, string>? settings = null,
        Uri? privacy = null
    ) => new(id, "Embed", loader ?? Loader, settings, privacy);

    [Test]
    public async Task Defaults_AreEmpty()
    {
        var model = Create();

        _ = await Assert.That(model.Settings).IsEmpty();
        _ = await Assert.That(model.PrivacyPolicyUrl).IsNull();
        _ = await Assert.That(model.Description).IsNull();
        _ = await Assert.That(model.ProviderId).IsEqualTo("embed");
        _ = await Assert.That(model.LoaderUrl).IsEqualTo(Loader);
    }

    [Test]
    [Arguments("")]
    [Arguments("Embed")]
    [Arguments("-embed")]
    [Arguments("em bed")]
    [Arguments("em_bed")]
    [Arguments("a234567890123456789012345678901234")]
    public async Task ProviderId_InvalidPattern_Rejected(string id)
    {
        _ = Assert.Throws<ArgumentException>(() => _ = Create(id));
        _ = Assert.Throws<ArgumentException>(() => _ = Create() with { ProviderId = id });
        _ = await Assert.That(Create("a-1").ProviderId).IsEqualTo("a-1");
    }

    [Test]
    [Arguments("https://cdn.example.test/loader.js")]
    [Arguments("//cdn.example.test/loader.js")]
    [Arguments("loader.js")]
    [Arguments("/a//b.js")]
    [Arguments("/a\\b.js")]
    [Arguments("/a\tb.js")]
    [Arguments("javascript:alert(1)")]
    public async Task LoaderUrl_NotSiteRelative_Rejected(string address)
    {
        var uri = new Uri(address, UriKind.RelativeOrAbsolute);
        _ = Assert.Throws<ArgumentException>(() => _ = Create(loader: uri));
        _ = Assert.Throws<ArgumentException>(() => _ = Create() with { LoaderUrl = uri });
        _ = await Assert.That(uri).IsNotNull();
    }

    [Test]
    public async Task Settings_ValidNames_AreCopied()
    {
        var source = new Dictionary<string, string> { ["data-repo"] = "a/b", ["data-x-1"] = "v" };
        var model = Create(settings: source);
        source["data-late"] = "x";

        _ = await Assert.That(model.Settings.Count).IsEqualTo(2);
        _ = await Assert.That(model.Settings["data-repo"]).IsEqualTo("a/b");
    }

    [Test]
    [Arguments("repo")]
    [Arguments("data-")]
    [Arguments("data-UPPER")]
    [Arguments("onclick")]
    [Arguments("data-a b")]
    [Arguments("data-a\"onload=x")]
    public async Task Settings_InvalidName_Rejected(string name)
    {
        var settings = new Dictionary<string, string> { [name] = "v" };
        _ = Assert.Throws<ArgumentException>(() => _ = Create(settings: settings));
        _ = Assert.Throws<ArgumentException>(() => _ = Create() with { Settings = settings });
        _ = await Assert.That(name).IsNotNull();
    }

    [Test]
    public async Task Settings_NameLongerThanLimit_Rejected()
    {
        var settings = new Dictionary<string, string> { ["data-" + new string('a', 49)] = "v" };

        _ = Assert.Throws<ArgumentException>(() => _ = Create(settings: settings));
        _ = await Assert
            .That(Create(settings: new Dictionary<string, string> { ["data-" + new string('a', 48)] = "v" }))
            .IsNotNull();
    }

    [Test]
    public async Task Settings_TooManyOrTooLong_Rejected()
    {
        var many = Enumerable
            .Range(0, ConsentPlaceholderModel.MaxSettings + 1)
            .ToDictionary(i => $"data-k{i}", _ => "v");
        var long_ = new Dictionary<string, string>
        {
            ["data-k"] = new string('x', ConsentPlaceholderModel.MaxSettingValueLength + 1),
        };
        var edge = new Dictionary<string, string>
        {
            ["data-k"] = new string('x', ConsentPlaceholderModel.MaxSettingValueLength),
        };

        _ = Assert.Throws<ArgumentException>(() => _ = Create(settings: many));
        _ = Assert.Throws<ArgumentException>(() => _ = Create(settings: long_));
        _ = await Assert.That(Create(settings: edge).Settings.Count).IsEqualTo(1);
    }

    [Test]
    public async Task PrivacyPolicyUrl_OnlyHttpOrSiteRelative()
    {
        _ = Assert.Throws<ArgumentException>(() => _ = Create(privacy: new Uri("javascript:alert(1)")));
        _ = Assert.Throws<ArgumentException>(() => _ = Create(privacy: new Uri("ftp://example.test/p")));
        _ = Assert.Throws<ArgumentException>(() =>
            _ = Create(privacy: new Uri("//x.test/p", UriKind.RelativeOrAbsolute))
        );
        _ = await Assert.That(Create(privacy: new Uri("https://example.test/privacy")).PrivacyPolicyUrl).IsNotNull();
        _ = await Assert.That(Create(privacy: new Uri("/privacy", UriKind.Relative)).PrivacyPolicyUrl).IsNotNull();
    }

    [Test]
    public async Task EmptyProviderName_Rejected()
    {
        _ = Assert.Throws<ArgumentException>(() => _ = new ConsentPlaceholderModel("embed", " ", Loader));
        _ = await Assert.That(Create() with { Description = "d" }).IsNotNull();
    }
}
