namespace NetEvolve.ForgeCMS.Tests.Integration.Documents;

using Microsoft.Extensions.DependencyInjection;

/// <summary>Model factory of the plugin test documents; reads the shared state like <see cref="DocumentHost.Model"/>.</summary>
internal static class PluginDocumentModels
{
    internal static async ValueTask<TestDocumentModel> Create(IServiceProvider services, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var state = services.GetRequiredService<TestDocumentState>();
        await Task.Yield();
        return state.Fail
            ? throw new InvalidOperationException("The document cannot be built.")
            : new TestDocumentModel(state.Text);
    }
}
