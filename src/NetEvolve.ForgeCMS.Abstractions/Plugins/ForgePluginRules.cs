namespace NetEvolve.ForgeCMS.Abstractions.Plugins;

using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

/// <summary>The rules a plugin's registrations are checked against, in one place.</summary>
internal static partial class ForgePluginRules
{
    private const int MaxHostLength = 253;
    private const int MaxPathLength = 128;
    private const int MaxTitleLength = 64;

    /// <summary>
    /// The address rules of a document: it starts with <c>/</c>, has no trailing slash, every segment consists of <c>a-z</c>,
    /// <c>0-9</c>, <c>.</c>, <c>_</c> and <c>-</c> and does not start with a dot, and the last segment has the extension
    /// <c>.xml</c> or <c>.txt</c> after a non-empty name. The single copy: the core calls it, too.
    /// </summary>
    /// <returns>The reason it is invalid, or <see langword="null"/>.</returns>
    internal static string? ValidateDocumentAddress(string? address)
    {
        if (string.IsNullOrEmpty(address) || address.Length > 200 || address[0] != '/')
        {
            return "it must start with '/' and be at most 200 characters long";
        }

        if (address[^1] == '/')
        {
            return "it must not end with '/'";
        }

        var segments = address[1..].Split('/');
        foreach (var segment in segments)
        {
            if (
                segment.Length == 0
                || segment[0] == '.'
                || !segment.All(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-')
            )
            {
                return "every segment must consist of a-z, 0-9, '.', '_' and '-' and not start with '.'";
            }
        }

        var last = segments[^1];
        return last.EndsWith(".xml", StringComparison.Ordinal) || last.EndsWith(".txt", StringComparison.Ordinal)
            ? null
            : "the last segment must end with '.xml' or '.txt'";
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{0,31}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    // Deliberately no IgnoreCase: with it, [a-z] also matches the Kelvin sign. Labels: 1 to 63 characters, no '-' at either end.
    [GeneratedRegex(
        "^https://(?<host>[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?(\\.[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*)(:(?<port>[1-9][0-9]{0,4}))?\\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex OriginPattern();

    [GeneratedRegex("^[a-z0-9_/-]+\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PathPattern();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex DiagnosticCodePattern();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]{0,31}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ArgumentNamePattern();

    private static readonly HashSet<string> CoreCodes = new(
        typeof(Diagnostics.ContentDiagnosticCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(static f => (string)f.GetRawConstantValue()!),
        StringComparer.OrdinalIgnoreCase
    );

    internal const int MaxDiagnosticCodes = 50;
    internal const int MaxDiagnosticArguments = 6;

    internal static bool IsCoreCode(string code) => CoreCodes.Contains(code);

    internal static bool IsValidDiagnosticCode(string code) => DiagnosticCodePattern().IsMatch(code);

    internal static bool IsValidArgumentName(string name) => ArgumentNamePattern().IsMatch(name);

    /// <summary>A code starts with the plugin name; hyphens of the name cannot occur in a code and are left out.</summary>
    internal static bool StartsWithPluginName(string code, string pluginName) =>
        code.StartsWith(
            pluginName.Replace("-", string.Empty, StringComparison.Ordinal),
            StringComparison.OrdinalIgnoreCase
        );

    internal static bool IsValidName(string? name) => name is not null && NamePattern().IsMatch(name);

    internal static bool IsValidDirectiveName(string name) =>
        name.Length > 0 && name.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>Returns the normalized origin, or <see langword="null"/> when <paramref name="source"/> is not an exact https origin.</summary>
    internal static string? NormalizeOrigin(string source)
    {
        var match = OriginPattern().Match(source);
        if (!match.Success)
        {
            return null;
        }

        var host = AsciiLower(match.Groups["host"].Value);
        var lastLabel = host[(host.LastIndexOf('.', StringComparison.Ordinal) + 1)..];

        // A top-level label never starts with a digit; this rejects the IPv4 forms (dotted, decimal, hex, octal) without parsing them.
        if (host.Length > MaxHostLength || char.IsAsciiDigit(lastLabel[0]))
        {
            return null;
        }

        var port = 443;
        if (match.Groups["port"].Success)
        {
            port = int.Parse(match.Groups["port"].Value, CultureInfo.InvariantCulture);
            if (port > 65535)
            {
                return null;
            }
        }

        // The platform parser has the last word: the host must be a DNS name for it, too.
        var origin =
            $"https://{host}{(port == 443 ? string.Empty : ":" + port.ToString(CultureInfo.InvariantCulture))}";
        return
            Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            && uri.HostNameType == UriHostNameType.Dns
            && uri.Port == port
            ? origin
            : null;
    }

    private static string AsciiLower(string value) =>
        string.Create(value.Length, value, static (span, v) => _ = System.Text.Ascii.ToLower(v, span, out _));

    internal static bool IsValidNavigationTitle(string title) =>
        title.Length is > 0 and <= MaxTitleLength && !title.Any(char.IsControl);

    internal static bool IsValidNavigationPath(string name, string path)
    {
        var prefix = $"/plugins/{name}";
        return path.Length <= MaxPathLength
            && (path == prefix || path.StartsWith(prefix + "/", StringComparison.Ordinal))
            && path[^1] != '/'
            && !path.Contains("//", StringComparison.Ordinal)
            && PathPattern().IsMatch(path);
    }

    /// <summary>Returns the route templates of the assembly that are not below <c>/plugins/{name}</c>.</summary>
    internal static IReadOnlyList<string> RoutesOutsidePrefix(Assembly assembly, string name)
    {
        var prefix = $"plugins/{name}";
        var outside = new List<string>();
        foreach (var type in TypesOf(assembly))
        {
            foreach (var route in type.GetCustomAttributes<RouteAttribute>(inherit: false))
            {
                var template = route.Template.TrimStart('/');
                if (template != prefix && !template.StartsWith(prefix + "/", StringComparison.Ordinal))
                {
                    outside.Add(route.Template);
                }
            }
        }

        return outside;
    }

    private static IEnumerable<Type> TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.OfType<Type>();
        }
    }
}
