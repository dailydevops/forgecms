namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A plugin with two text documents on one slot.</summary>
public sealed class LlmsPlugin : IForgePlugin
{
    public string Name => "llms";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin
            .AddDocument<TestTextSlot, TestTextComponent, TestDocumentModel>(
                "/llms.txt",
                ForgeDocumentContentType.Text,
                PluginDocumentModels.Create
            )
            .AddDocument<TestTextSlot, TestTextComponent, TestDocumentModel>(
                "/llms-full.txt",
                ForgeDocumentContentType.Text,
                PluginDocumentModels.Create
            );
    }
}
