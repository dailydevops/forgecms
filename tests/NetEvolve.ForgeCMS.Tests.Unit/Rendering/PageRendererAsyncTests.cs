namespace NetEvolve.ForgeCMS.Tests.Unit.Rendering;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Rendering;

public class PageRendererAsyncTests
{
    // Regression for #562: a render that completes asynchronously must not leave the dispatcher of the renderer.
    [Test]
    public async Task RenderAsync_ComponentCompletesAsynchronously_RendersHtml(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var services = new ServiceCollection()
            .AddSingleton<IForgeTemplateResolver>(new SlotResolver())
            .BuildServiceProvider();
        var renderer = new PageRenderer(null!, services, NullLoggerFactory.Instance);
        var document = new DocumentDefinition(
            "/async.xml",
            DocumentContentType.Xml,
            typeof(AsyncSlot),
            (_, _) => ValueTask.FromResult<ForgeModel>(new ForgeModel()),
            null
        );

        for (var i = 0; i < 50; i++)
        {
            var bytes = await renderer.RenderAsync(new DocumentTarget(document), cancellationToken);
            _ = await Assert.That(System.Text.Encoding.UTF8.GetString(bytes)).Contains("done");
        }
    }
}
