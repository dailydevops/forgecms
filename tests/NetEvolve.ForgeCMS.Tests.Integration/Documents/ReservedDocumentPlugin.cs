namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A plugin whose document lies on a reserved prefix.</summary>
public sealed class ReservedDocumentPlugin : IForgePlugin
{
    public string Name => "reserved";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDocument<TestXmlSlot, TestXmlComponent, TestDocumentModel>(
            "/media/plugin.xml",
            ForgeDocumentContentType.Xml,
            PluginDocumentModels.Create
        );
    }
}
