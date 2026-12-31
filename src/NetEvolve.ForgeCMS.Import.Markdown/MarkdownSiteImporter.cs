namespace NetEvolve.ForgeCMS.Import.Markdown;

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>
/// Imports a Jekyll or Hugo site from a <c>.zip</c>. Markdown files become items, sections and Jekyll collections become collections.
/// Liquid tags and shortcodes are not translated: each one is reported with file and line and stays in the body. Assets are not part of
/// the import contract and are skipped with a note. The archive is untrusted: entry names are never used as file system paths.
/// </summary>
public sealed partial class MarkdownSiteImporter : IContentImporter
{
    private const string PagesCollection = "pages";
    private const string PostsCollection = "posts";

    private static readonly string[] JekyllIgnoredDirectories =
    [
        "_layouts",
        "_includes",
        "_data",
        "_sass",
        "_site",
        "_plugins",
    ];

    private static readonly string[] IgnoredFiles =
    [
        "readme.md",
        "changelog.md",
        "contributing.md",
        "license.md",
        "code_of_conduct.md",
    ];

    private static readonly string[] IgnoredFields = ["layout", "id", "owner"];

    private readonly MarkdownImportLimits _limits;

    /// <summary>Initializes a new instance of the <see cref="MarkdownSiteImporter"/> class.</summary>
    public MarkdownSiteImporter()
        : this(new MarkdownImportLimits()) { }

    internal MarkdownSiteImporter(MarkdownImportLimits limits) => _limits = limits;

    /// <inheritdoc/>
    public string Id => "markdown";

    /// <inheritdoc/>
    public string NameKey => "Markdown site (Jekyll or Hugo)";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Extensions { get; } = [".zip"];

    /// <inheritdoc/>
    public async ValueTask<ImportReport> ImportAsync(
        ImportRequest request,
        IProgress<ImportProgress>? progress,
        CancellationToken ct
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        var sink = request.Sink;
        try
        {
            using var zip = new ZipArchive(request.Source, ZipArchiveMode.Read, leaveOpen: true);
            await ImportArchiveAsync(zip, sink, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            Error(sink, "The file is not a valid zip archive.");
        }

        return sink.CreateReport();
    }

    private async ValueTask ImportArchiveAsync(ZipArchive zip, IImportSink sink, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var entries = zip.Entries;
        if (entries.Count > _limits.MaxEntries)
        {
            Error(sink, $"The archive has more than {_limits.MaxEntries} entries and is rejected.");
            return;
        }

        if (entries.Sum(e => e.Length) > _limits.MaxTotalBytes)
        {
            Error(sink, "The archive is larger than allowed when unpacked and is rejected.");
            return;
        }

        var files = new List<(string Name, string Path, ZipArchiveEntry Entry)>();
        foreach (var entry in entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/', StringComparison.Ordinal))
            {
                continue;
            }

            if (!IsSafe(name))
            {
                Error(sink, $"The entry '{Clean(name)}' has an unsafe name and is rejected.");
                continue;
            }

            files.Add((entry.FullName, name, entry));
        }

        var paths = StripRoot(files.ConvertAll(f => f.Path));
        var hugo = paths.Any(p => p.StartsWith("content/", StringComparison.Ordinal));
        long total = 0;
        foreach (var index in Enumerable.Range(0, files.Count).OrderBy(i => paths[i], StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var path = paths[index];
            var shown = Clean(path);
            var target = Locate(path, hugo);
            if (target is null)
            {
                sink.AddProblem(new(ImportProblemSeverity.Info, $"'{shown}' is not imported ({Reason(path)})."));
                continue;
            }

            var read = await ReadAsync(files[index].Entry, ct).ConfigureAwait(false);
            if (read is null)
            {
                sink.Fail(shown, "The file is larger than allowed or not valid UTF-8 text.");
                continue;
            }

            total += read.Length;
            if (total > _limits.MaxTotalBytes)
            {
                Error(sink, "The unpacked content is larger than allowed; the import stops here.");
                return;
            }

            await ImportFileAsync(sink, shown, read, target, ct).ConfigureAwait(false);
        }
    }

    private static async ValueTask ImportFileAsync(
        IImportSink sink,
        string shown,
        string text,
        Target target,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        FrontMatter front;
        try
        {
            front = FrontMatter.Parse(text);
        }
        catch (FormatException ex)
        {
            sink.Fail(shown, ex.Message);
            return;
        }

        var slug = Slug(
            front.Values.TryGetValue("slug", out var s) && s is string custom && custom.Length > 0
                ? custom
                : target.Name
        );
        var collection = Slug(target.Collection);
        if (slug.Length == 0 || collection.Length == 0)
        {
            sink.Fail(shown, "No usable file name could be derived.");
            return;
        }

        var segments = target.Directories.Select(Slug).Where(d => d.Length > 0).Prepend(collection);
        var contentPath = string.Join('/', segments) + "/" + slug + ".md";
        void Note(ImportProblemSeverity severity, string message) =>
            sink.AddProblem(new(severity, message, contentPath));

        foreach (var field in IgnoredFields.Where(front.Values.ContainsKey))
        {
            Note(ImportProblemSeverity.Info, $"'{shown}': the front matter field '{field}' is ignored.");
        }

        var date = Date(front.Values, "date") ?? Date(front.Values, "publishDate") ?? target.Date;
        var draft = target.Draft || Flag(front.Values, "draft") == true || Flag(front.Values, "published") == false;
        var metadata = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in front.Values)
        {
            if (key is "title" or "date" or "draft" or "published" or "slug" or "weight" || IgnoredFields.Contains(key))
            {
                continue;
            }

            metadata[key] = key is "tags" or "categories" ? List(value) : value;
        }

        var lineNumber = front.BodyStartLine;
        foreach (var line in front.Body.Split('\n'))
        {
            foreach (Match match in Shortcodes().Matches(line))
            {
                Note(
                    ImportProblemSeverity.Warning,
                    $"'{shown}', line {lineNumber}: '{Clean(match.Value, 60)}' is not translated and stays in the text."
                );
            }

            lineNumber++;
        }

        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = collection,
            Path = new ContentPath(contentPath),
            Title =
                front.Values.TryGetValue("title", out var t) && t is string title && title.Length > 0
                    ? title
                    : Humanize(slug),
            Date = date,
            Draft = draft,
            Order =
                front.Values.TryGetValue("weight", out var w)
                && int.TryParse(w as string, CultureInfo.InvariantCulture, out var order)
                    ? order
                    : null,
            Metadata = metadata,
            Body = front.Body,
        };
        _ = await sink.WriteAsync(item, ct).ConfigureAwait(false);
    }

    private async ValueTask<string?> ReadAsync(ZipArchiveEntry entry, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (entry.Length > _limits.MaxEntryBytes)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var stream = await entry.OpenAsync(ct).ConfigureAwait(false);
        await using var disposable = stream.ConfigureAwait(false);
        var chunk = new byte[16 * 1024];
        int count;
        while ((count = await stream.ReadAsync(chunk, ct).ConfigureAwait(false)) > 0)
        {
            // The declared length can lie; the count of bytes actually read is what is capped.
            if (buffer.Length + count > _limits.MaxEntryBytes)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, count), ct).ConfigureAwait(false);
        }

        try
        {
            return new UTF8Encoding(false, true).GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static bool IsSafe(string name)
    {
        if (
            name.StartsWith('/', StringComparison.Ordinal)
            || (name.Length > 1 && name[1] == ':')
            || name.Contains('\0', StringComparison.Ordinal)
        )
        {
            return false;
        }

        return !name.Split('/').Contains("..");
    }

    // A zip made from a repository usually wraps everything in one folder.
    private static List<string> StripRoot(List<string> paths)
    {
        if (paths.Count == 0)
        {
            return paths;
        }

        var root = paths[0].Split('/')[0];
        var wrapped =
            root is not ("content" or "_posts" or "_drafts" or "_pages")
            && paths.TrueForAll(p =>
                p.Contains('/', StringComparison.Ordinal) && p.StartsWith(root + "/", StringComparison.Ordinal)
            );
        return wrapped ? paths.ConvertAll(p => p[(root.Length + 1)..]) : paths;
    }

    private sealed record Target(
        string Collection,
        IReadOnlyList<string> Directories,
        string Name,
        DateTimeOffset? Date,
        bool Draft
    );

    private static string Reason(string path) =>
        IsMarkdown(path)
            ? "not part of the site content"
            : "only Markdown is imported; images and other assets are skipped";

    private static bool IsMarkdown(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase);

    private static Target? Locate(string path, bool hugo)
    {
        if (!IsMarkdown(path))
        {
            return null;
        }

        var parts = path.Split('/');
        var file = Path.GetFileNameWithoutExtension(parts[^1]);
        var dirs = parts[..^1];
        return hugo ? LocateHugo(dirs, file) : LocateJekyll(dirs, file, parts[^1]);
    }

    private static Target? LocateHugo(string[] dirs, string file)
    {
        if (dirs.Length == 0 || dirs[0] != "content")
        {
            return null;
        }

        var rel = dirs[1..];
        if (rel.Length == 0)
        {
            return new(PagesCollection, [], file, null, false);
        }

        // content/<section>/<bundle>/index.md is a leaf bundle: the item is named after the folder.
        if (file == "index" && rel.Length >= 2)
        {
            return new(rel[0], rel[1..^1], rel[^1], null, false);
        }

        return new(rel[0], rel[1..], file, null, false);
    }

    private static Target? LocateJekyll(string[] dirs, string file, string fileName)
    {
        if (dirs.Length == 0)
        {
            return IgnoredFiles.Contains(fileName, StringComparer.OrdinalIgnoreCase)
                ? null
                : new(PagesCollection, [], file, null, false);
        }

        var special = Array.FindIndex(dirs, d => d.StartsWith('_', StringComparison.Ordinal));
        if (special < 0)
        {
            return dirs.Any(d => d.StartsWith('.', StringComparison.Ordinal))
                ? null
                : new(PagesCollection, dirs, file, null, false);
        }

        var folder = dirs[special];
        var after = dirs[(special + 1)..];
        if (JekyllIgnoredDirectories.Contains(folder) || dirs.Any(d => d.StartsWith('.', StringComparison.Ordinal)))
        {
            return null;
        }

        switch (folder)
        {
            case "_posts":
            case "_drafts":
                var match = PostName().Match(file);
                var date = match.Success
                    ? DateTimeOffset.TryParseExact(
                        match.Groups[1].Value,
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal,
                        out var d
                    )
                        ? d
                        : (DateTimeOffset?)null
                    : null;
                return new(
                    PostsCollection,
                    after,
                    match.Success ? match.Groups[2].Value : file,
                    date,
                    folder == "_drafts"
                );
            case "_pages":
                return new(PagesCollection, after, file, null, false);
            default:
                return new(folder[1..], after, file, null, false);
        }
    }

    private static DateTimeOffset? Date(Dictionary<string, object?> values, string key) =>
        values.TryGetValue(key, out var v)
        && v is string text
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : null;

    private static bool? Flag(Dictionary<string, object?> values, string key) =>
        values.TryGetValue(key, out var v) && v is string text && bool.TryParse(text, out var flag) ? flag : null;

    private static List<object?> List(object? value) =>
        value switch
        {
            List<object?> list => list,
            string text =>
            [
                .. text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            ],
            _ => [],
        };

    private static string Slug(string value) => UnsafeCharacters().Replace(value.Trim(), "-").Trim('-', '.');

    private static string Humanize(string slug)
    {
        var text = slug.Replace('-', ' ').Replace('_', ' ').Trim();
        return text.Length == 0 ? slug : char.ToUpperInvariant(text[0]) + text[1..];
    }

    // Entry names are client input: strip control characters and cap the length before they reach a message.
    private static string Clean(string value, int max = 200)
    {
        var clean = new string([.. value.Where(c => !char.IsControl(c))]);
        return clean.Length > max ? clean[..max] + "..." : clean;
    }

    private static void Error(IImportSink sink, string message) =>
        sink.AddProblem(new(ImportProblemSeverity.Error, message));

    [GeneratedRegex(@"\{%.*?%\}|\{\{[<%].*?[>%]\}\}", RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shortcodes();

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})-(.+)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PostName();

    [GeneratedRegex(@"[^A-Za-z0-9._-]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnsafeCharacters();
}
