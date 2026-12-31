namespace NetEvolve.ForgeCMS.Translation.DeepL;

using Microsoft.Extensions.Options;

/// <summary>Options of the DeepL translation provider, bound from the host configuration section <c>ForgeCms:Translation:DeepL</c>.</summary>
public sealed class DeepLOptions
{
    /// <summary>The configuration section the options are bound from.</summary>
    public const string SectionName = "ForgeCms:Translation:DeepL";

    /// <summary>The name of the <see cref="HttpClient"/> the provider uses; the host can configure it through <c>AddHttpClient</c>.</summary>
    public const string HttpClientName = "forgecms-translation-deepl";

    /// <summary>Gets or sets the DeepL API key. It is read from the host configuration only and never logged or put into a failure reason.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Gets or sets the base address of the API: <c>https://api.deepl.com</c> (Pro, the default) or <c>https://api-free.deepl.com</c> (Free).</summary>
    public Uri BaseUrl { get; set; } = new("https://api.deepl.com");

    /// <summary>Gets or sets the time one request may take. The default is 30 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
