namespace NetEvolve.ForgeCMS.Tests.Integration;

public class PlaceholderTests
{
    [Test]
    public async Task RunnerWorks() => await Assert.That(Environment.ProcessorCount).IsGreaterThan(0);
}
