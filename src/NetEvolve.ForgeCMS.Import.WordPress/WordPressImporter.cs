namespace NetEvolve.ForgeCMS.Import.WordPress;

using System.Globalization;
using System.Text;
using System.Xml;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>
/// Imports a WordPress export (WXR): posts into the <c>posts</c> collection, pages into <c>pages</c> and attachments as assets below
/// <c>media/uploads/</c>. The source is a bare <c>.xml</c> file or a <c>.zip</c> with the XML file and an optional <c>uploads/</c> folder.
/// It never downloads anything: an attachment is taken over only when its file is part of the package.
/// </summary>
public sealed class WordPressImporter : IContentImporter
{
    private const string UploadsMarker = "/wp-content/uploads/";

    // Below media/, the only area that asset stores write and the site routes.
    private const string AssetPrefix = "media/uploads/";

    private static readonly Dictionary<string, string> MediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".pdf"] = "application/pdf",
        [".mp3"] = "audio/mpeg",
        [".mp4"] = "video/mp4",
        [".txt"] = "text/plain",
    };

    /// <inheritdoc/>
    public string Id => "wordpress";

    /// <inheritdoc/>
    public string NameKey => "Import.WordPress";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Extensions { get; } = [".xml", ".zip"];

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
        WordPressSource source;
        WxrDocument document;
        try
        {
            source = await WordPressSource.ReadAsync(request.Source, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return Reject(sink, "The package is not a usable zip file or exceeds the size limits.");
        }

        await using (source.ConfigureAwait(false))
        {
            try
            {
                document = WxrReader.Read(source.Xml);
            }
            catch (XmlException)
            {
                return Reject(
                    sink,
                    "The export was rejected: it is not well-formed WordPress XML, it declares a DTD or entities, or it exceeds the size and depth limits."
                );
            }

            if (source.UnsafeEntries > 0)
            {
                sink.AddProblem(
                    new(
                        ImportProblemSeverity.Warning,
                        $"{source.UnsafeEntries} package entries with an unsafe name were ignored."
                    )
                );
            }

            await ImportItemsAsync(document, source, sink, ct).ConfigureAwait(false);
            return sink.CreateReport();
        }
    }

    private static ImportReport Reject(IImportSink sink, string message)
    {
        sink.AddProblem(new(ImportProblemSeverity.Error, message));
        return sink.CreateReport();
    }

    private static async ValueTask ImportItemsAsync(
        WxrDocument document,
        WordPressSource source,
        IImportSink sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        HashSet<string> ignoredTypes = new(StringComparer.Ordinal);
        foreach (var item in document.Items)
        {
            ct.ThrowIfCancellationRequested();
            switch (item.PostType)
            {
                case "post":
                    await ImportContentAsync(item, "posts", document, sink, ct).ConfigureAwait(false);
                    break;
                case "page":
                    await ImportContentAsync(item, "pages", document, sink, ct).ConfigureAwait(false);
                    break;
                case "attachment":
                    await ImportAttachmentAsync(item, source, sink, ct).ConfigureAwait(false);
                    break;
                default:
                    if (ignoredTypes.Add(Clean(item.PostType ?? "unknown", 40)))
                    {
                        sink.AddProblem(
                            new(
                                ImportProblemSeverity.Info,
                                $"Items of the type '{Clean(item.PostType ?? "unknown", 40)}' are not imported."
                            )
                        );
                    }

                    break;
            }
        }
    }

    private static async ValueTask ImportContentAsync(
        WxrItem item,
        string collection,
        WxrDocument document,
        IImportSink sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var label = Clean(item.Title ?? item.Name ?? item.Id ?? "item", 60);
        var slug = Slug(item);
        if (slug is null || !ContentPath.TryCreate($"{collection}/{slug}.md", out var path))
        {
            sink.Fail($"{collection}/{label}", "The slug is empty or not valid; the item is not imported.");
            return;
        }

        var status = item.Status ?? "publish";
        var draft = status != "publish";
        if (status is "trash" or "auto-draft" or "inherit")
        {
            sink.AddProblem(
                new(ImportProblemSeverity.Info, $"The item has the status '{status}' and is not imported.", path.Value)
            );
            return;
        }

        if (draft)
        {
            sink.AddProblem(
                new(
                    ImportProblemSeverity.Warning,
                    $"The item is not published (status '{Clean(status, 20)}'); it is imported as a draft.",
                    path.Value
                )
            );
        }

        HashSet<string> dropped = new(StringComparer.OrdinalIgnoreCase);
        var body = HtmlToMarkdown.Convert(item.Html ?? string.Empty, dropped);
        foreach (var tag in dropped.Order(StringComparer.OrdinalIgnoreCase))
        {
            sink.AddProblem(
                new(ImportProblemSeverity.Warning, $"The tag <{tag}> was dropped from the content.", path.Value)
            );
        }

        Dictionary<string, object?> metadata = [];
        if (item.Categories.Count > 0)
        {
            metadata["categories"] = item
                .Categories.Select(c => Clean(c, 100))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        if (item.Tags.Count > 0)
        {
            metadata["tags"] = item.Tags.Select(c => Clean(c, 100)).Distinct(StringComparer.Ordinal).ToArray();
        }

        if (item.Creator is { Length: > 0 } login && document.Authors.TryGetValue(login, out var display))
        {
            metadata["author"] = Clean(display, 100);
        }

        var title = Clean(item.Title ?? string.Empty, 200);
        _ = await sink.WriteAsync(
                new ContentItem
                {
                    Id = ContentId.New(),
                    Collection = collection,
                    Path = path,
                    Title = title.Length == 0 ? slug : title,
                    Date = ParseDate(item),
                    Draft = draft,
                    Metadata = metadata,
                    Body = body,
                },
                ct
            )
            .ConfigureAwait(false);
    }

    private static async ValueTask ImportAttachmentAsync(
        WxrItem item,
        WordPressSource source,
        IImportSink sink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var url = item.AttachmentUrl?.Trim();
        if (
            string.IsNullOrEmpty(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
        )
        {
            sink.AddProblem(new(ImportProblemSeverity.Warning, "An attachment without a usable address was ignored."));
            return;
        }

        var shown = Clean(url, 200);
        var relative = RelativeUploadPath(uri);
        if (relative is null || !AssetPath.TryCreate($"{AssetPrefix}{relative}", out var path))
        {
            sink.AddProblem(
                new(ImportProblemSeverity.Warning, $"The attachment path is not valid; media not included: {shown}")
            );
            return;
        }

        if (!MediaTypes.TryGetValue(Path.GetExtension(relative), out var contentType))
        {
            sink.AddProblem(
                new(ImportProblemSeverity.Warning, $"The media type is not supported; media not included: {shown}")
            );
            return;
        }

        MemoryStream? content;
        try
        {
            content = await source.OpenUploadAsync(relative, ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            sink.Fail(path.Value, "The file is too large or the package exceeds its size limit.");
            return;
        }

        if (content is null)
        {
            sink.AddProblem(new(ImportProblemSeverity.Info, $"Media not included: {shown}"));
            return;
        }

        await using (content.ConfigureAwait(false))
        {
            _ = await sink.WriteAssetAsync(new ImportAsset(path, content, contentType), ct).ConfigureAwait(false);
        }
    }

    // Only characters that are safe in a file name survive; anything else makes the attachment unusable. Names with a leading
    // dot (hidden entries, "." and "..") are never addressable as assets.
    private static string? RelativeUploadPath(Uri uri)
    {
        var raw = Uri.UnescapeDataString(uri.AbsolutePath);
        var index = raw.IndexOf(UploadsMarker, StringComparison.Ordinal);
        var relative =
            index >= 0
                ? raw[(index + UploadsMarker.Length)..]
                : raw[(raw.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        var segments = relative.Split('/');
        return segments.All(s => s.Length is > 0 and <= 120 && s[0] != '.' && s.All(IsSafeFileChar))
            ? string.Join('/', segments)
            : null;
    }

    private static bool IsSafeFileChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_';

    private static string? Slug(WxrItem item)
    {
        var raw = item.Name?.Trim();
        if (
            raw is { Length: > 0 }
            && (raw.Contains("..", StringComparison.Ordinal) || raw.AsSpan().IndexOfAny('/', '\\') >= 0)
        )
        {
            return null;
        }

        var slug = Sanitize(raw);
        if (slug.Length == 0)
        {
            slug = Sanitize(item.Title);
        }

        if (slug.Length == 0 && item.Id is { Length: > 0 })
        {
            slug = "item-" + Sanitize(item.Id);
        }

        return slug.Length is > 0 and <= 100 ? slug
            : slug.Length > 100 ? slug[..100].TrimEnd('-')
            : null;
    }

    private static string Sanitize(string? value)
    {
        var builder = new StringBuilder();
        foreach (var c in value ?? string.Empty)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                _ = builder.Append(char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                _ = builder.Append('-');
            }
        }

        return builder.ToString().TrimEnd('-');
    }

    private static DateTimeOffset? ParseDate(WxrItem item)
    {
        const DateTimeStyles Style = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
        foreach (var value in new[] { item.DateGmt, item.Date })
        {
            if (
                value is not null
                && !value.StartsWith("0000", StringComparison.Ordinal)
                && DateTimeOffset.TryParseExact(
                    value,
                    "yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture,
                    Style,
                    out var date
                )
            )
            {
                return date;
            }
        }

        return
            item.PubDate is not null
            && DateTimeOffset.TryParse(
                item.PubDate,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var pub
            )
            ? pub
            : null;
    }

    // Free text that ends up in a message or a title: no control characters, bounded.
    private static string Clean(string value, int max)
    {
        var text = new string([.. value.Where(c => !char.IsControl(c))]).Trim();
        return text.Length > max ? text[..max] : text;
    }
}
