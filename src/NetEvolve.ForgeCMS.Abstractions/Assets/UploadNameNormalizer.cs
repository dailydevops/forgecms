namespace NetEvolve.ForgeCMS.Abstractions.Assets;

using System.Text;

/// <summary>
/// Builds the stored name of an upload from the name the client sent. The <c>SaveAsset</c> handler validates and never renames;
/// the caller that offers uploads (the admin, plugins, host code) applies this helper before it sends the command.
/// </summary>
public static class UploadNameNormalizer
{
    /// <summary>The longest stored file name, extension included.</summary>
    public const int MaxNameLength = 100;

    /// <summary>The most folder levels below <c>media/</c>.</summary>
    public const int MaxFolderLevels = 8;

    private const int MaxExtensionLength = 20;

    private const string Fallback = "file";

    private const string Root = "media";

    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal)
    {
        "con",
        "prn",
        "aux",
        "nul",
        "com1",
        "com2",
        "com3",
        "com4",
        "com5",
        "com6",
        "com7",
        "com8",
        "com9",
        "lpt1",
        "lpt2",
        "lpt3",
        "lpt4",
        "lpt5",
        "lpt6",
        "lpt7",
        "lpt8",
        "lpt9",
    };

    /// <summary>
    /// Normalizes a client file name: only the last segment counts (never a client path), lower case, only
    /// <c>a-z 0-9 . _ -</c> (anything else becomes <c>-</c>), no leading dot, at most 100 characters, no reserved
    /// Windows name, and every dot but the last one is defused (<c>x.php.png</c> becomes <c>x-php.png</c>).
    /// </summary>
    public static string NormalizeFileName(string clientName) => Normalize(LastSegment(clientName), true);

    /// <summary>
    /// Builds <c>media/&lt;folders&gt;/&lt;name&gt;</c> from an optional folder and a client file name. Folder segments are
    /// normalized like names, without an extension; <c>.</c>, <c>..</c> and empty segments and a leading <c>media</c> segment
    /// are dropped. More than eight folder levels below <c>media/</c> yield <see langword="false"/>.
    /// </summary>
    public static bool TryBuildPath(string? folder, string clientName, out AssetPath path)
    {
        List<string> segments = [];
        if (!string.IsNullOrEmpty(folder))
        {
            foreach (var raw in folder.Split('/', '\\'))
            {
                if (raw.Length == 0 || raw is "." or "..")
                {
                    continue;
                }

                if (segments.Count == 0 && string.Equals(raw, Root, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                segments.Add(Normalize(raw, false));
            }
        }

        if (segments.Count > MaxFolderLevels)
        {
            path = default;
            return false;
        }

        path = new AssetPath($"{Root}/{string.Concat(segments.Select(s => s + "/"))}{NormalizeFileName(clientName)}");
        return true;
    }

    private static string LastSegment(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value[(value.AsSpan().LastIndexOfAny('/', '\\') + 1)..];
    }

    private static string Normalize(string segment, bool keepExtension)
    {
        var sb = new StringBuilder(segment.Length);
        foreach (var raw in segment)
        {
            var c = raw is >= 'A' and <= 'Z' ? (char)(raw | 0x20) : raw;
            _ = sb.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' ? c : '-');
        }

        var text = sb.ToString().Trim('.');
        var dot = keepExtension ? text.AsSpan().LastIndexOf('.') : -1;
        var stem = (dot < 0 ? text : text[..dot]).Replace('.', '-');
        var extension = dot < 0 ? string.Empty : text[dot..];
        if (extension.Length > MaxExtensionLength)
        {
            extension = extension[..MaxExtensionLength];
        }

        if (stem.Length == 0)
        {
            stem = Fallback;
        }

        if (ReservedNames.Contains(stem))
        {
            stem = "_" + stem;
        }

        var limit = MaxNameLength - extension.Length;
        return (stem.Length > limit ? stem[..limit] : stem) + extension;
    }
}
