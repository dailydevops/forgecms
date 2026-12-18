namespace NetEvolve.ForgeCMS.Tests.Unit.Abstractions.Assets;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;

public class AssetUsageContractTests
{
    [Test]
    public async Task MaxLimit_IsOneHundred_AndStatusValuesAreStable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var max = IAssetUsage.MaxLimit;

        _ = await Assert.That(max).IsEqualTo(100);
        var values = Enum.GetValues<AssetUsageStatus>().Select(v => $"{v}={(int)v}");

        _ = await Assert.That(string.Join(' ', values)).IsEqualTo("Current=0 Stale=1 Incomplete=2 NotReady=3");
    }

    [Test]
    public async Task Result_HasValueEquality_OnItsComponents(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var users = new[] { new ContentPath("pages/a.md") };

        var result = new AssetUsageResult(users, true, AssetUsageStatus.Stale);

        _ = await Assert.That(result.Users).IsSameReferenceAs(users);
        _ = await Assert.That(result.HasMore).IsTrue();
        _ = await Assert.That(result with { HasMore = false }).IsNotEqualTo(result);
        _ = await Assert.That(result with { }).IsEqualTo(result);
    }
}
