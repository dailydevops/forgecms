namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.PostgreSql.Settings;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;

/// <summary>Runs the <see cref="ISiteSettingsStore"/> behavior against <see cref="PostgreSqlSiteSettingsStore"/> on a PostgreSQL container.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlSiteSettingsStoreTests(PostgreSqlFixture postgres)
{
    private PostgreSqlSiteSettingsStore Create()
    {
        using var command = postgres.Content.CreateCommand("TRUNCATE site_settings_section");
        _ = command.ExecuteNonQuery();
        return new PostgreSqlSiteSettingsStore(postgres.Content);
    }

    [Test]
    public async Task WriteThenRead_RoundTripsTypedValues(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();
        await store.WriteAsync(
            "general",
            new Dictionary<string, object?>
            {
                ["title"] = "Site",
                ["count"] = 3L,
                ["on"] = true,
                ["none"] = null,
                ["tags"] = new List<object?> { "a", "b" },
            },
            ct
        );

        var read = await store.ReadAsync("general", ct);

        _ = await Assert.That(read).IsNotNull();
        _ = await Assert.That(read!["title"]).IsEqualTo("Site");
        _ = await Assert.That(read["count"]).IsEqualTo(3L);
        _ = await Assert.That(read["on"] is true).IsTrue();
        _ = await Assert.That(read["none"]).IsNull();
        _ = await Assert.That(read.ContainsKey("none")).IsTrue();
        _ = await Assert.That(((List<object?>)read["tags"]!).Cast<string>()).IsEquivalentTo(["a", "b"]);
    }

    [Test]
    public async Task Write_ReplacesTheWholeSectionAndKeepsOthers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();
        await store.WriteAsync("a", new Dictionary<string, object?> { ["x"] = "1", ["y"] = "2" }, ct);
        await store.WriteAsync("b", new Dictionary<string, object?> { ["z"] = "9" }, ct);

        await store.WriteAsync("a", new Dictionary<string, object?> { ["x"] = "3" }, ct);

        var a = await store.ReadAsync("a", ct);
        _ = await Assert.That(a!.Keys).IsEquivalentTo(["x"]);
        _ = await Assert.That(a["x"]).IsEqualTo("3");
        _ = await Assert.That((await store.ReadAsync("b", ct))!["z"]).IsEqualTo("9");
    }

    [Test]
    public async Task Read_UnknownSection_ReturnsNull(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();

        _ = await Assert.That(await store.ReadAsync("missing", ct)).IsNull();
    }

    [Test]
    public async Task Write_EmptyValues_ReadsAsEmptyNotNull(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();
        await store.WriteAsync("empty", new Dictionary<string, object?>(), ct);

        var read = await store.ReadAsync("empty", ct);

        _ = await Assert.That(read).IsNotNull();
        _ = await Assert.That(read!.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Write_ConcurrentWriters_LeaveOneCompleteWinner(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();

        await Task.WhenAll(
            Enumerable
                .Range(0, 20)
                .Select(i =>
                    store
                        .WriteAsync("race", new Dictionary<string, object?> { ["a"] = $"v{i}", ["b"] = $"v{i}" }, ct)
                        .AsTask()
                )
        );

        var read = await store.ReadAsync("race", ct);
        _ = await Assert.That(read!.Count).IsEqualTo(2);
        _ = await Assert.That(read["a"]).IsEqualTo(read["b"]);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task BadSectionName_IsRejected(string section, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();

        _ = await Assert.That(async () => await store.ReadAsync(section, ct)).Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await store.WriteAsync(section, new Dictionary<string, object?>(), ct))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task SectionNameLongerThanTheLimit_IsRejectedAndTheLimitIsAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();
        var longest = new string('s', PostgreSqlSiteSettingsStore.MaxSectionLength);
        await store.WriteAsync(longest, new Dictionary<string, object?> { ["k"] = "v" }, ct);

        _ = await Assert.That(await store.ReadAsync(longest, ct)).IsNotNull();
        _ = await Assert.That(async () => await store.ReadAsync(longest + "x", ct)).Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await store.WriteAsync(longest + "x", new Dictionary<string, object?>(), ct))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task SectionName_IsPassedAsParameter_NotConcatenated(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = Create();
        const string Evil = "x'; DROP TABLE site_settings_section; --";
        await store.WriteAsync(Evil, new Dictionary<string, object?> { ["k"] = "v" }, ct);

        _ = await Assert.That((await store.ReadAsync(Evil, ct))!["k"]).IsEqualTo("v");
    }

    [Test]
    public async Task AddPostgreSqlSiteSettingsStore_ReplacesTheInMemoryStore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build()).AddLogging();
        _ = services.AddSingleton(postgres.Content);
        _ = services.AddForgeCms().UseTempAuditDirectory().AddPostgreSqlSiteSettingsStore();
        await using var sp = services.BuildServiceProvider();

        var store = sp.GetRequiredService<ISiteSettingsStore>();

        _ = await Assert.That(store).IsTypeOf<PostgreSqlSiteSettingsStore>();
        _ = await Assert.That(sp.GetRequiredService<PostgreSqlSiteSettingsStore>()).IsSameReferenceAs(store);
    }
}
