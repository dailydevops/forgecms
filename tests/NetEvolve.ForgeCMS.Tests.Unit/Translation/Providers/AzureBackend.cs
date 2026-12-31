namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using System.Text.Json;
using System.Web;

internal sealed class AzureBackend : FakeHttpBackend
{
    protected override (IReadOnlyList<string> Texts, string? Source, string? Target) Parse(string body, Uri uri)
    {
        using var json = JsonDocument.Parse(body);
        var query = HttpUtility.ParseQueryString(uri.Query);
        return (
            [.. json.RootElement.EnumerateArray().Select(e => e.GetProperty("Text").GetString()!)],
            query["from"],
            query["to"]
        );
    }

    protected override string Render(IReadOnlyList<string> outputs) =>
        JsonSerializer.Serialize(outputs.Select(t => new { translations = new[] { new { text = t, to = "de" } } }));
}
