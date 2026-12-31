namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>An importer double that hands over a fixed list of items and optionally fails or warns.</summary>
internal sealed class FakeImporter(string id = "fake", params string[] extensions) : IContentImporter
{
    public string Id => id;

    public string NameKey => "Fake importer";

    public IReadOnlyCollection<string> Extensions { get; } = extensions.Length == 0 ? [".zip"] : extensions;

    public List<ContentItem> Items { get; } = [];

    public List<ImportRequest> Requests { get; } = [];

    public async ValueTask<ImportReport> ImportAsync(
        ImportRequest request,
        IProgress<ImportProgress>? progress,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        Requests.Add(request);
        request.Sink.AddProblem(new(ImportProblemSeverity.Info, "Read the source."));
        foreach (var item in Items)
        {
            _ = await request.Sink.WriteAsync(item, ct);
        }

        request.Sink.Fail("broken.md", "The front matter is not valid.");
        return request.Sink.CreateReport();
    }

    public static ContentItem Item(string path, string body = "Body", string title = "Title") =>
        new()
        {
            Id = ContentId.New(),
            Collection = "docs",
            Path = new ContentPath(path),
            Title = title,
            Body = body,
        };
}
