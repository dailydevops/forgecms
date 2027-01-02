namespace NetEvolve.ForgeCMS.FlatFile.Settings;

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.FlatFile.Configuration;
using NetEvolve.ForgeCMS.FlatFile.Content;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;

/// <summary>
/// Stores settings sections as top-level keys of <c>forgecms.yaml</c>. A write replaces only the text of the section's
/// own entry: comments outside the section, other sections and their order stay as they are. Comments inside the
/// replaced section are lost, later YAML documents are kept. The file is replaced atomically, only inside the content
/// root; the new text is parsed
/// before it is written. The file watcher does not report a write of this store again: a caller that writes directly
/// publishes <c>SiteConfigurationChanged</c> itself, as <c>ISiteSettings.SaveAsync</c> does. The core sections
/// (<c>site</c>, <c>collections</c>, <c>publishing</c>, <c>consent</c>) are not writable.
/// </summary>
public sealed partial class FlatFileSiteSettingsStore : ISiteSettingsStore, IDisposable
{
    private const string FileName = "forgecms.yaml";
    private static readonly string[] CoreSections = ["site", "collections", "publishing", "consent"];
    private static readonly ISerializer Serializer = new SerializerBuilder().DisableAliases().Build();

    private readonly PathGuard _guard;
    private readonly SiteConfigurationLoader? _loader;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Initializes a new instance of the <see cref="FlatFileSiteSettingsStore"/> class.</summary>
    /// <param name="guard">The guard of the content root.</param>
    /// <param name="loader">The loader that is reloaded after a write; <see langword="null"/> leaves that to the file watcher.</param>
    public FlatFileSiteSettingsStore(PathGuard guard, SiteConfigurationLoader? loader = null)
    {
        ArgumentNullException.ThrowIfNull(guard);
        _guard = guard;
        _loader = loader;
        loader?.WriteGate = _gate;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SectionPattern();

    /// <inheritdoc />
    public async ValueTask<IReadOnlyDictionary<string, object?>?> ReadAsync(
        string section,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(section);
        var (_, root) = Parse(await ReadFileAsync(cancellationToken).ConfigureAwait(false));
        var entry = Find(root, section);
        return entry is null
            ? null
            : ToObject(entry.Value.Value) as IReadOnlyDictionary<string, object?> ?? new Dictionary<string, object?>();
    }

    /// <inheritdoc />
    public async ValueTask WriteAsync(
        string section,
        IReadOnlyDictionary<string, object?> values,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(values);
        if (!SectionPattern().IsMatch(section) || CoreSections.Contains(section, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{section}' is not a writable settings section.", nameof(section));
        }

        var block = Serializer
            .Serialize(new Dictionary<string, object?> { [section] = Normalize(values, section) })
            .TrimEnd();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var before = await ReadBytesAsync(cancellationToken).ConfigureAwait(false);
            using var reader = new StreamReader(new MemoryStream(before));
            var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            var (_, root) = Parse(text);
            var entry = Find(root, section);
            // The block follows the indent of the top-level keys; a key outside that column would move to another level.
            var indent = (int)(root.Children.Keys.FirstOrDefault()?.Start.Column ?? 1) - 1;
            var pad = new string(' ', indent);
            var indented = block.Replace("\n", "\n" + pad, StringComparison.Ordinal);
            var updated = entry is null
                ? text.TrimEnd() + "\n" + pad + indented + "\n"
                : string.Concat(
                    text.AsSpan(0, (int)entry.Value.Key.Start.Index),
                    indented,
                    text.AsSpan(EndOf(text, root, entry.Value.Key, indent))
                );

            // Validate before write: the result must parse and the section must read back as serialized.
            var (_, check) = Parse(updated);
            if (!Equals(Find(check, section)?.Value, Find(Parse(block).Root, section)?.Value))
            {
                throw new InvalidOperationException("The settings could not be stored.");
            }

            var bytes = new UTF8Encoding(false).GetBytes(updated);
            try
            {
                await AtomicFileWriter
                    .WriteAsync(_guard.Resolve(FileName), bytes, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException("The site configuration cannot be written.", ex);
            }

            _loader?.ExpectOwnWrite(before, bytes);
            _ = _loader?.Reload();
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private async Task<string> ReadFileAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await File.ReadAllTextAsync(_guard.Resolve(FileName), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("The site configuration cannot be read.", ex);
        }
    }

    private async Task<byte[]> ReadBytesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await File.ReadAllBytesAsync(_guard.Resolve(FileName), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("The site configuration cannot be read.", ex);
        }
    }

    private static (YamlStream Stream, YamlMappingNode Root) Parse(string text)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException ex)
        {
            throw new InvalidOperationException("The site configuration is not valid YAML.", ex);
        }

        return
            stream.Documents.Count > 0
            && stream.Documents[0].RootNode is YamlMappingNode { Style: not MappingStyle.Flow } root
            ? (stream, root)
            : throw new InvalidOperationException("The site configuration root must be a block mapping.");
    }

    private static KeyValuePair<YamlNode, YamlNode>? Find(YamlMappingNode root, string section) =>
        root
            .Children.Cast<KeyValuePair<YamlNode, YamlNode>?>()
            .FirstOrDefault(c =>
                c!.Value.Key is YamlScalarNode { Value: var k } && string.Equals(k, section, StringComparison.Ordinal)
            );

    // Only valid for text that Parse accepted. The mark is where the '---' or '...' after the first document starts.
    private static int EndOfFirstDocument(string text)
    {
        var parser = new Parser(new StringReader(text));
        _ = parser.Consume<StreamStart>();
        _ = parser.Consume<DocumentStart>();
        parser.SkipThisAndNestedEvents();
        return (int)parser.Consume<DocumentEnd>().Start.Index;
    }

    // The end mark of a block value is not reliable. The entry ends where the next top-level entry begins (for the last one,
    // where the first document ends), minus the blank and comment lines not indented deeper than the top-level keys in front
    // of it: those belong to what follows.
    private static int EndOf(string text, YamlMappingNode root, YamlNode key, int indent)
    {
        var next = root.Children.Keys.FirstOrDefault(k => k.Start.Index > key.Start.Index);
        var head = text.AsSpan(0, next is null ? EndOfFirstDocument(text) : (int)next.Start.Index).TrimEnd();
        while (true)
        {
            var lineStart = head.LastIndexOf('\n') + 1;
            var line = head[lineStart..];
            var comment = line.TrimStart(' ');
            if (lineStart == 0 || !comment.StartsWith('#') || line.Length - comment.Length > indent)
            {
                return head.Length;
            }

            head = head[..lineStart].TrimEnd();
        }
    }

    private static object? Normalize(object? value, string path) =>
        value switch
        {
            null => null,
            string or bool => value,
            IFormattable f
                when value
                    is sbyte
                        or byte
                        or short
                        or ushort
                        or int
                        or uint
                        or long
                        or ulong
                        or float
                        or double
                        or decimal => f.ToString(null, CultureInfo.InvariantCulture),
            IEnumerable<KeyValuePair<string, object?>> map => map.ToDictionary(
                p => p.Key,
                p => Normalize(p.Value, $"{path}.{p.Key}"),
                StringComparer.Ordinal
            ),
            System.Collections.IEnumerable list => list.Cast<object?>().Select(v => Normalize(v, path)).ToList(),
            _ => throw new ArgumentException($"The value of '{path}' has an unsupported type.", nameof(value)),
        };

    private static object? ToObject(YamlNode node) =>
        node switch
        {
            YamlScalarNode s => s.Value,
            YamlSequenceNode q => q.Children.Select(ToObject).ToList(),
            YamlMappingNode m => m.Children.ToDictionary(
                c => ((YamlScalarNode)c.Key).Value ?? string.Empty,
                c => ToObject(c.Value),
                StringComparer.Ordinal
            ),
            _ => null,
        };
}
