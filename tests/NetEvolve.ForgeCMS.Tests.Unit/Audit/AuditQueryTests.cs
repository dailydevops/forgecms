namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;

/// <summary>A query is always bounded and consistent.</summary>
public sealed class AuditQueryTests
{
    [Test]
    public async Task Bounds_AreAccepted()
    {
        _ = await Assert.That(new AuditQuery(1).PageSize).IsEqualTo(1);
        _ = await Assert
            .That(new AuditQuery(AuditQuery.MaxPageSize, AuditQuery.MaxSkip).PageSize)
            .IsEqualTo(AuditQuery.MaxPageSize);
    }

    [Test]
    public async Task OutOfRange_IsRefused()
    {
        _ = await Assert.That(() => new AuditQuery(0)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => new AuditQuery(AuditQuery.MaxPageSize + 1)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => new AuditQuery(10, -1)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert.That(() => new AuditQuery(10, AuditQuery.MaxSkip + 1)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(() => new AuditQuery(10, targetType: (AuditTargetType)9))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task EmptyOrReversedRange_IsRefused()
    {
        var at = DateTimeOffset.UnixEpoch;

        _ = await Assert.That(() => new AuditQuery(10, from: at, to: at)).Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(() => new AuditQuery(10, from: at, to: at.AddSeconds(-1)))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task InvalidSubject_IsRefused()
    {
        _ = await Assert.That(() => new AuditQuery(10, subjectId: "a\nb")).Throws<ArgumentException>();
        _ = await Assert.That(() => new AuditQuery(10, subjectId: "")).Throws<ArgumentException>();
    }
}
