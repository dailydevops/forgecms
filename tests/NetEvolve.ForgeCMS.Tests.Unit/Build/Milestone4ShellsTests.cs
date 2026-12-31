namespace NetEvolve.ForgeCMS.Tests.Unit.Build;

public class Milestone4ShellsTests
{
    [Test]
    [Arguments("NetEvolve.ForgeCMS.Assets.Processing.NetVips")]
    [Arguments("NetEvolve.ForgeCMS.Translation.DeepL")]
    [Arguments("NetEvolve.ForgeCMS.Translation.Azure")]
    [Arguments("NetEvolve.ForgeCMS.Translation.AI")]
    public async Task Shell_AssemblyLoads(string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var assembly = System.Reflection.Assembly.Load(name);

        _ = await Assert.That(assembly.GetName().Name).IsEqualTo(name);
    }
}
