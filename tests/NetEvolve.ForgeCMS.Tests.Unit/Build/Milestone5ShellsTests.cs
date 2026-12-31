namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

public class Milestone5ShellsTests
{
    [Test]
    [Arguments("NetEvolve.ForgeCMS.Import.Markdown")]
    [Arguments("NetEvolve.ForgeCMS.Import.WordPress")]
    public async Task Shell_AssemblyLoads(string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var assembly = System.Reflection.Assembly.Load(name);

        _ = await Assert.That(assembly.GetName().Name).IsEqualTo(name);
    }
}
