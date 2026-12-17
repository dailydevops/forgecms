namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using NetEvolve.ForgeCMS.Routing;

public class LogTextTests
{
    [Test]
    public async Task Clean_ReplacesControlAndSeparatorCharacters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LogText.Clean("a\r\nb\tc\u2028d\u2029e\u0000f")).IsEqualTo("a??b?c?d?e?f");
    }

    [Test]
    public async Task Clean_CutsAt200Characters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var cleaned = LogText.Clean(new string('x', 500));

        _ = await Assert.That(cleaned).IsEqualTo(new string('x', 200) + "...");
        _ = await Assert.That(LogText.Clean(new string('x', 200))).IsEqualTo(new string('x', 200));
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task Clean_NullOrEmpty_IsEmpty(string? value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(LogText.Clean(value)).IsEmpty();
    }
}
