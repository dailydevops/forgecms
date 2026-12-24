namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.NuGet;

/// <summary>Synthetic example responses in the shape of the documented NuGet search service.</summary>
internal static class NuGetSamples
{
    internal static string Response(
        string id = "Synthetic.Package",
        string version = "2.1.0",
        string downloads = "\"totalDownloads\": 1234567,"
    ) => $$"""
        {
          "totalHits": 1,
          "data": [
            {
              "id": "{{id}}",
              "version": "{{version}}",
              "description": "A synthetic package.",
              {{downloads}}
              "verified": false,
              "versions": [
                { "version": "2.0.0", "downloads": 1000000, "@id": "https://example.invalid/2.0.0.json" },
                { "version": "2.1.0", "downloads": 234567, "@id": "https://example.invalid/2.1.0.json" }
              ]
            }
          ]
        }
        """;
}
