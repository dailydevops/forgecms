namespace NetEvolve.ForgeCMS.Tests.Unit.Import.MarkdownSites;

using System.IO.Compression;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Import.Markdown;

/// <summary>Builds small synthetic zip sites and records what an importer hands to the sink.</summary>
internal static class MarkdownSiteBuilder
{
    public static MemoryStream Zip(params (string Name, string Content)[] files)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                var entry = zip.CreateEntry(name);
                using var writer = entry.Open();
                writer.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        stream.Position = 0;
        return stream;
    }

    public static async Task<(ImportReport Report, RecordingSink Sink)> RunAsync(
        Stream source,
        CancellationToken ct,
        MarkdownSiteImporter? importer = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var sink = new RecordingSink();
        var report = await (importer ?? new MarkdownSiteImporter()).ImportAsync(
            new ImportRequest
            {
                Source = source,
                SourceName = "site.zip",
                Sink = sink,
            },
            null,
            ct
        );
        return (report, sink);
    }
}
