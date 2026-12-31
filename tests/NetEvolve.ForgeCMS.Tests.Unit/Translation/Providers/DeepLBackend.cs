namespace NetEvolve.ForgeCMS.Tests.Unit.Translation.Providers;

using System.Text.Json;

internal sealed class DeepLBackend : FakeHttpBackend
{
    protected override (IReadOnlyList<string> Texts, string? Source, string? Target) Parse(string body, Uri uri)
    {
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        return (
            [.. root.GetProperty("text").EnumerateArray().Select(e => e.GetString()!)],
            root.GetProperty("source_lang").GetString(),
            root.GetProperty("target_lang").GetString()
        );
    }

    protected override string Render(IReadOnlyList<string> outputs) =>
        JsonSerializer.Serialize(
            new { translations = outputs.Select(t => new { detected_source_language = "EN", text = t }) }
        );
}
