namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Routing;

public class PageNumberTests
{
    [Test]
    [Arguments("1", 1)]
    [Arguments("2", 2)]
    [Arguments("10", 10)]
    [Arguments("2147483647", int.MaxValue)]
    public async Task TryParse_PlainPositiveInteger_IsAccepted(string text, int expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageNumber.TryParse(text, out var page)).IsTrue();
        _ = await Assert.That(page).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("0")]
    [Arguments("01")]
    [Arguments("+1")]
    [Arguments("-1")]
    [Arguments("1.0")]
    [Arguments(" 1")]
    [Arguments("1 ")]
    [Arguments("1e2")]
    [Arguments("\u0661")]
    [Arguments("2147483648")]
    public async Task TryParse_Anything_Else_IsRejected(string? text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageNumber.TryParse(text, out _)).IsFalse();
    }

    [Test]
    public async Task FitsOffset_RejectsAnOffsetBeyondInt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(PageNumber.FitsOffset(1, 100)).IsTrue();
        _ = await Assert.That(PageNumber.FitsOffset(int.MaxValue, 1)).IsTrue();
        _ = await Assert.That(PageNumber.FitsOffset(int.MaxValue, 2)).IsFalse();
    }
}
