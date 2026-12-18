namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>An entry cannot be built from values that would break a line-based log or exceed the bounds.</summary>
public sealed class AuditEntryTests
{
    private static AuditEntry Make(
        string id = "id-1",
        string? subject = "user-1",
        string target = "docs/a.md",
        string? targetId = "tid",
        string? version = "v1",
        DateTimeOffset? at = null,
        AuditSource source = AuditSource.Admin
    ) =>
        new(
            id,
            at ?? DateTimeOffset.UnixEpoch,
            subject,
            source,
            AuditAction.Created,
            AuditTargetType.Content,
            target,
            targetId,
            version
        );

    [Test]
    public async Task ValidValues_AreKept_AndTimeBecomesUtc()
    {
        var entry = Make(at: new DateTimeOffset(2030, 1, 1, 13, 0, 0, TimeSpan.FromHours(1)));

        _ = await Assert.That(entry.Timestamp).IsEqualTo(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));
        _ = await Assert.That(entry.Timestamp.Offset).IsEqualTo(TimeSpan.Zero);
        _ = await Assert.That(entry.SubjectId).IsEqualTo("user-1");
        _ = await Assert.That(entry.Target).IsEqualTo("docs/a.md");
    }

    [Test]
    public async Task OptionalValues_MayBeNull()
    {
        var entry = Make(subject: null, targetId: null, version: null, source: AuditSource.FileSystem);

        _ = await Assert.That(entry.SubjectId).IsNull();
        _ = await Assert.That(entry.TargetId).IsNull();
        _ = await Assert.That(entry.Version).IsNull();
    }

    [Test]
    [Arguments("a\nb")]
    [Arguments("a\rb")]
    [Arguments("a\r\nb")]
    [Arguments("a\u2028b")]
    [Arguments("a\u2029b")]
    [Arguments("a\u0085b")]
    [Arguments("a\0b")]
    [Arguments("a\tb")]
    [Arguments("a\u001bb")]
    public async Task HostileText_IsRefusedInEveryTextField(string hostile)
    {
        _ = await Assert.That(() => Make(id: hostile)).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(target: hostile)).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(targetId: hostile)).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(version: hostile)).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(subject: hostile)).Throws<ArgumentException>();
    }

    [Test]
    public async Task EmptyAndTooLongText_IsRefused()
    {
        _ = await Assert.That(() => Make(id: "")).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(target: " ")).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(targetId: "")).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(subject: "")).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(id: new string('a', AuditEntry.MaxIdLength + 1))).Throws<ArgumentException>();
        _ = await Assert
            .That(() => Make(target: new string('a', AuditEntry.MaxTargetLength + 1)))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => Make(targetId: new string('a', AuditEntry.MaxTargetIdLength + 1)))
            .Throws<ArgumentException>();
        _ = await Assert
            .That(() => Make(version: new string('a', AuditEntry.MaxVersionLength + 1)))
            .Throws<ArgumentException>();
        _ = await Assert.That(() => Make(subject: new string('a', 257))).Throws<ArgumentException>();
        _ = await Assert.That(() => Make(target: new string('a', AuditEntry.MaxTargetLength))).ThrowsNothing();
    }

    [Test]
    public async Task UndefinedEnumValues_AreRefused()
    {
        _ = await Assert
            .That(() =>
                new AuditEntry(
                    "i",
                    DateTimeOffset.UnixEpoch,
                    null,
                    (AuditSource)9,
                    AuditAction.Created,
                    AuditTargetType.Asset,
                    "t",
                    null,
                    null
                )
            )
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(() =>
                new AuditEntry(
                    "i",
                    DateTimeOffset.UnixEpoch,
                    null,
                    AuditSource.Admin,
                    (AuditAction)9,
                    AuditTargetType.Asset,
                    "t",
                    null,
                    null
                )
            )
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(() =>
                new AuditEntry(
                    "i",
                    DateTimeOffset.UnixEpoch,
                    null,
                    AuditSource.Admin,
                    AuditAction.Created,
                    (AuditTargetType)9,
                    "t",
                    null,
                    null
                )
            )
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Contract_HasNoMemberToChangeOrDeleteEntries()
    {
        var names = typeof(IAuditStore).GetMethods().Select(m => m.Name).Order().ToList();

        _ = await Assert.That(names).IsEquivalentTo(["AppendAsync", "ReadAsync"]);
    }

    [Test]
    public async Task Entry_HasNoPersonalOrContentFields()
    {
        var names = typeof(AuditEntry)
            .GetProperties()
            .Select(p => p.Name)
            .Where(n => n != "EqualityContract")
            .Order()
            .ToList();

        _ = await Assert
            .That(names)
            .IsEquivalentTo([
                "Action",
                "Id",
                "Source",
                "SubjectId",
                "Target",
                "TargetId",
                "TargetType",
                "Timestamp",
                "Version",
            ]);
    }
}
