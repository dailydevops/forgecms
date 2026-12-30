namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A plugin with one XML document.</summary>
public sealed class XmlDocumentPlugin : IForgePlugin
{
    public string Name => "xmldoc";

    public void Configure(IForgePluginBuilder plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        _ = plugin.AddDocument<TestXmlSlot, TestXmlComponent, TestDocumentModel>(
            "/plugin.xml",
            ForgeDocumentContentType.Xml,
            PluginDocumentModels.Create
        );
    }
}
