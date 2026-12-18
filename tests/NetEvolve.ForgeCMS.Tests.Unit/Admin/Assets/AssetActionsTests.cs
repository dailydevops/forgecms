namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The actions of the assets page, called directly as a crafted circuit call would: no page, no hidden button.</summary>
public class AssetActionsTests
{
    private static async Task<AssetActionResult> Upload(
        AssetHost host,
        string name,
        byte[]? bytes = null,
        long? size = null
    )
    {
        var (actions, scope) = host.Actions();
        using var guard = scope;
        bytes ??= AssetHost.Png;
        return await actions.UploadAsync(name, size ?? bytes.Length, AssetHost.Open(bytes), default);
    }

    private static async Task<AssetActionResult> Replace(
        AssetHost host,
        AssetInfo current,
        byte[]? bytes = null,
        AssetVersion? version = null
    )
    {
        var (actions, scope) = host.Actions();
        using var guard = scope;
        bytes ??= AssetHost.Png;
        return await actions.ReplaceAsync(
            current with
            {
                Version = version ?? current.Version,
            },
            bytes.Length,
            AssetHost.Open(bytes),
            default
        );
    }

    private static async Task<AssetInfo> Seed(AssetHost host, string path = "media/seed.png") =>
        await host.Roles.Assets.SaveAsync(
            new AssetPath(path),
            new MemoryStream(AssetHost.Png),
            "image/png",
            null,
            default
        );

    [Test]
    [Arguments(RoleHost.AuthorClaim, true)]
    [Arguments(RoleHost.EditorClaim, true)]
    [Arguments(RoleHost.AdminClaim, true)]
    [Arguments(RoleHost.ViewerClaim, false)]
    public async Task Upload_Matrix(string role, bool allowed)
    {
        using var host = new AssetHost(role);

        var result = await Upload(host, "photo.png");

        _ = await Assert.That(result.IsSuccess).IsEqualTo(allowed);
        _ = await Assert.That((await host.StoredPathsAsync()).Count).IsEqualTo(allowed ? 1 : 0);
        if (!allowed)
        {
            _ = await Assert.That(result.ErrorKey).IsEqualTo("NotPermitted");
        }
    }

    [Test]
    [Arguments(RoleHost.AuthorClaim, false)]
    [Arguments(RoleHost.EditorClaim, true)]
    [Arguments(RoleHost.AdminClaim, true)]
    [Arguments(RoleHost.ViewerClaim, false)]
    public async Task Replace_Matrix(string role, bool allowed)
    {
        using var host = new AssetHost(role);
        var seed = await Seed(host);

        var result = await Replace(host, seed);

        _ = await Assert.That(result.IsSuccess).IsEqualTo(allowed);
        var current = (await host.Roles.Assets.GetAsync(seed.Path, default))!.Info;
        _ = await Assert.That(current.Version != seed.Version).IsEqualTo(allowed);
        if (!allowed)
        {
            _ = await Assert.That(result.ErrorKey).IsEqualTo("NotPermitted");
        }
    }

    [Test]
    public async Task Replace_KeepsTheIdAndPath()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        var seed = await Seed(host);

        var result = await Replace(host, seed);

        _ = await Assert.That(result.Path).IsEqualTo(seed.Path);
        _ = await Assert.That((await host.Roles.Assets.GetAsync(seed.Path, default))!.Info.Id).IsEqualTo(seed.Id);
    }

    [Test]
    public async Task Replace_WithAStaleVersion_IsAConflictAndChangesNothing()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        var seed = await Seed(host);
        var newer = await host.Roles.Assets.SaveAsync(
            seed.Path,
            new MemoryStream(AssetHost.Png),
            "image/png",
            seed.Version,
            default
        );

        var result = await Replace(host, seed);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("ReplaceConflict");
        _ = await Assert
            .That((await host.Roles.Assets.GetAsync(seed.Path, default))!.Info.Version)
            .IsEqualTo(newer.Version);
    }

    [Test]
    public async Task Replace_OfAnAssetThatIsGone_IsRefusedWithAMessage()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        var seed = await Seed(host);
        await host.Roles.Assets.DeleteAsync(seed.Path, seed.Version, default);

        var result = await Replace(host, seed);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("ReplaceGone");
    }

    [Test]
    public async Task Replace_WithAnotherType_IsRefusedAsMismatch()
    {
        using var host = new AssetHost(RoleHost.EditorClaim);
        var seed = await Seed(host);

        var result = await Replace(host, seed, [1, 2, 3, 4, 5, 6, 7, 8, 9]);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("RejectedSignatureMismatch");
    }

    [Test]
    public async Task Upload_TakenName_GetsACounterSuffixAndNothingIsReplaced()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var first = await Upload(host, "photo.png");
        var before = (await host.Roles.Assets.GetAsync(new AssetPath("media/photo.png"), default))!.Info;

        var second = await Upload(host, "photo.png");
        var third = await Upload(host, "Photo.PNG");

        _ = await Assert.That(first.Path!.Value.Value).IsEqualTo("media/photo.png");
        _ = await Assert.That(second.Path!.Value.Value).IsEqualTo("media/photo-2.png");
        _ = await Assert.That(third.Path!.Value.Value).IsEqualTo("media/photo-3.png");
        var after = (await host.Roles.Assets.GetAsync(new AssetPath("media/photo.png"), default))!.Info;
        _ = await Assert.That(after.Version).IsEqualTo(before.Version);
    }

    [Test]
    public async Task Upload_EveryNameTaken_IsRefusedAfterBoundedAttempts()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        _ = await Seed(host, "media/photo.png");
        for (var i = 2; i <= AssetActions.MaxNameAttempts; i++)
        {
            _ = await Seed(host, $"media/photo-{i}.png");
        }

        var result = await Upload(host, "photo.png");

        _ = await Assert.That(result.ErrorKey).IsEqualTo("NameTaken");
        _ = await Assert.That((await host.StoredPathsAsync()).Count).IsEqualTo(AssetActions.MaxNameAttempts);
    }

    [Test]
    public async Task Upload_SuffixKeepsTheNameWithinTheLengthLimit()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var name = new string('a', 200) + ".png";
        _ = await Upload(host, name);

        var second = await Upload(host, name);

        _ = await Assert
            .That(second.Path!.Value.Value.Length)
            .IsEqualTo("media/".Length + UploadNameNormalizer.MaxNameLength);
        _ = await Assert.That(second.Path!.Value.Value.EndsWith("-2.png", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    [Arguments("../../evil.png")]
    [Arguments("..\\..\\evil.png")]
    [Arguments("/etc/evil.png")]
    [Arguments("C:\\evil.png")]
    [Arguments("a\0b\r\n.png")]
    [Arguments("tab\there.png")]
    [Arguments("con.png")]
    [Arguments("NUL.png")]
    [Arguments("x.php.png")]
    [Arguments("x.php.png.png")]
    [Arguments(".htaccess.png")]
    [Arguments("..png")]
    [Arguments("<script>.png")]
    [Arguments("%2e%2e%2fevil.png")]
    [Arguments("évil name.png")]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Upload_HostileNames_NeverReachTheStoreUnnormalized(string clientName)
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var result = await Upload(host, clientName);

        var paths = await host.StoredPathsAsync();
        _ = await Assert.That(paths.Count).IsEqualTo(result.IsSuccess ? 1 : 0);
        foreach (var path in paths)
        {
            _ = await Assert.That(path).Matches("^media/[a-z0-9_-][a-z0-9._-]{0,99}$");
            _ = await Assert.That(path).DoesNotContain("..");
            _ = await Assert.That(path).IsEqualTo($"media/{UploadNameNormalizer.NormalizeFileName(clientName)}");
        }
    }

    [Test]
    public async Task Upload_VeryLongName_IsCut()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var result = await Upload(host, new string('z', 5000) + ".png");

        _ = await Assert.That(result.Path!.Value.Value.Length).IsLessThanOrEqualTo("media/".Length + 100);
    }

    [Test]
    public async Task Upload_BadContent_ShowsTheReasonAndStoresNothing()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);

        var wrongType = await Upload(host, "a.png", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        var unsupported = await Upload(host, "a.svg", AssetHost.Png);

        _ = await Assert.That(wrongType.ErrorKey).IsEqualTo("RejectedSignatureMismatch");
        _ = await Assert.That(unsupported.ErrorKey).IsEqualTo("RejectedUnsupportedType");
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_DeclaredSizeOverTheLimit_IsRefusedBeforeReading()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim, limit: 64);
        var opened = false;
        var (actions, scope) = host.Actions();
        using var guard = scope;

        var result = await actions.UploadAsync(
            "a.png",
            1000,
            _ =>
            {
                opened = true;
                return new MemoryStream(AssetHost.Png);
            },
            default
        );

        _ = await Assert.That(result.ErrorKey).IsEqualTo("RejectedTooLarge");
        _ = await Assert.That(opened).IsFalse();
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_StreamThatStopsAtTheLimit_IsRefusedWhileReading()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim, limit: 64);
        long passed = 0;
        var (actions, scope) = host.Actions();
        using var guard = scope;

        // The browser stream throws an IOException when the client sends more than it announced.
        var result = await actions.UploadAsync(
            "a.png",
            10,
            max =>
            {
                passed = max;
                return new ThrowingStream();
            },
            default
        );

        _ = await Assert.That(passed).IsEqualTo(64L);
        _ = await Assert.That(result.ErrorKey).IsEqualTo("RejectedTooLarge");
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_ContentLongerThanTheLimitDespiteASmallDeclaredSize_IsRefusedByTheCore()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim, limit: 64);
        var bytes = new byte[500];
        AssetHost.Png.CopyTo(bytes, 0);

        var result = await Upload(host, "a.png", bytes, size: 10);

        _ = await Assert.That(result.ErrorKey).IsEqualTo("RejectedTooLarge");
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_WithoutRegisteredLimits_IsRefused()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        host.RemoveLimits();

        var result = await Upload(host, "a.png");

        _ = await Assert.That(result.ErrorKey).IsEqualTo("UploadsUnavailable");
        _ = await Assert.That(await host.StoredPathsAsync()).IsEmpty();
    }

    [Test]
    public async Task Upload_ReadFailure_IsAGenericMessage()
    {
        using var host = new AssetHost(RoleHost.AuthorClaim);
        var (actions, scope) = host.Actions();
        using var guard = scope;

        var result = await actions.UploadAsync(
            "a.png",
            10,
            _ => throw new InvalidOperationException("secret internal detail"),
            default
        );

        _ = await Assert.That(result.ErrorKey).IsEqualTo("UploadFailed");
    }

    [Test]
    public async Task EveryRejectionReason_HasAMessageKey()
    {
        foreach (var reason in Enum.GetValues<UploadRejectionReason>())
        {
            _ = await Assert.That(AssetActions.ReasonKey(reason)).IsEqualTo($"Rejected{reason}");
        }
    }

    private sealed class ThrowingStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("limit");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("limit");

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => throw new IOException("limit");
    }
}
