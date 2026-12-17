namespace NetEvolve.ForgeCMS.Tests.Unit.Markdown;

using Markdig;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

public class MarkdownContractsTests
{
    private static readonly Type TokenType = typeof(CancellationToken);

    [Test]
    public async Task IMarkdownRenderer_RenderItemOverload_HasExpectedSignature()
    {
        var method = typeof(IMarkdownRenderer).GetMethod(
            nameof(IMarkdownRenderer.RenderAsync),
            [typeof(ContentItem), TokenType]
        );

        _ = await Assert.That(method).IsNotNull();
        _ = await Assert.That(method!.ReturnType).IsEqualTo(typeof(ValueTask<string>));
        _ = await Assert.That(method.GetParameters()[1].IsOptional).IsTrue();
    }

    [Test]
    public async Task IMarkdownRenderer_RenderStringOverload_HasExpectedSignature()
    {
        var method = typeof(IMarkdownRenderer).GetMethod(
            nameof(IMarkdownRenderer.RenderAsync),
            [typeof(string), TokenType]
        );

        _ = await Assert.That(method).IsNotNull();
        _ = await Assert.That(method!.ReturnType).IsEqualTo(typeof(ValueTask<string>));
        _ = await Assert.That(method.GetParameters()[1].IsOptional).IsTrue();
    }

    [Test]
    public async Task IMarkdownPipelineConfigurator_Configure_HasExpectedSignature()
    {
        var method = typeof(IMarkdownPipelineConfigurator).GetMethod(nameof(IMarkdownPipelineConfigurator.Configure));

        _ = await Assert.That(method).IsNotNull();
        _ = await Assert.That(method!.ReturnType).IsEqualTo(typeof(void));
        _ = await Assert.That(method.GetParameters().Single().ParameterType).IsEqualTo(typeof(MarkdownPipelineBuilder));
    }
}
