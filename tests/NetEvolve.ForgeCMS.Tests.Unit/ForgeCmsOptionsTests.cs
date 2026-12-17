namespace NetEvolve.ForgeCMS.Tests.Unit;

public class ForgeCmsOptionsTests
{
    [Test]
    public async Task DisableHtml_Default_IsFalse() =>
        _ = await Assert.That(new ForgeCmsOptions().DisableHtml).IsFalse();
}
