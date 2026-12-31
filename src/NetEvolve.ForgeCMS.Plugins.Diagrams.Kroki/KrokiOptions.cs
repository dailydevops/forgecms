namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;

/// <summary>Options of the Kroki diagram plugin.</summary>
public sealed class KrokiOptions
{
    /// <summary>The name of the <see cref="System.Net.Http.HttpClient"/> the plugin uses; the host can configure it through <c>AddHttpClient</c>.</summary>
    public const string HttpClientName = "forgecms-kroki";

    /// <summary>
    /// Gets or sets the base address of the Kroki service. The default <c>http://kroki</c> is the name of the Kroki resource of the
    /// AppHost. The plugin sends synchronously, which skips service discovery, so when this is not set the address is taken from the
    /// configuration key <c>services:kroki:http:0</c> (environment <c>services__kroki__http__0</c>) that Aspire provides; an address set
    /// here always wins. Only the effective address is ever requested.
    /// </summary>
    public Uri BaseUrl
    {
        get => _baseUrl ?? DefaultBaseUrl;
        set => _baseUrl = value;
    }

    internal static readonly Uri DefaultBaseUrl = new("http://kroki");

    private Uri? _baseUrl;

    internal bool IsBaseUrlExplicit => _baseUrl is not null;

    /// <summary>Gets or sets the fenced code block languages that are rendered. Names are lower case (they are the Kroki diagram type); matching a code block ignores case.</summary>
    public HashSet<string> Languages { get; } =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "plantuml",
            "c4plantuml",
            "graphviz",
            "dot",
            "d2",
            "ditaa",
            "erd",
            "nomnoml",
            "pikchr",
            "svgbob",
            "blockdiag",
            "seqdiag",
            "wavedrom",
            "vega",
            "vegalite",
        };

    /// <summary>Gets or sets the time a request to the service may take. The default is 10 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets or sets the largest SVG, in bytes, that is accepted. The default is 1 MiB.</summary>
    public int MaxSvgBytes { get; set; } = 1024 * 1024;

    internal KrokiOptions Validated()
    {
        if (
            BaseUrl is not { IsAbsoluteUri: true } url
            || url.Scheme is not ("http" or "https")
            || url.UserInfo.Length > 0
            || url.Query.Length > 0
            || url.Fragment.Length > 0
        )
        {
            throw new ArgumentException(
                "BaseUrl must be an absolute http or https address without credentials, query or fragment.",
                nameof(BaseUrl)
            );
        }

        if (
            Languages is null
            || Languages.Any(l =>
                string.IsNullOrWhiteSpace(l)
                || !l.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
            )
        )
        {
            throw new ArgumentException(
                "Languages must hold lower-case names of letters, digits and '-'.",
                nameof(Languages)
            );
        }

        if (Timeout <= TimeSpan.Zero || Timeout > TimeSpan.FromMinutes(2))
        {
            throw new ArgumentException("Timeout must be positive and at most two minutes.", nameof(Timeout));
        }

        if (MaxSvgBytes is < 1 or > 16 * 1024 * 1024)
        {
            throw new ArgumentException("MaxSvgBytes must be between 1 and 16 MiB.", nameof(MaxSvgBytes));
        }

        return this;
    }
}
