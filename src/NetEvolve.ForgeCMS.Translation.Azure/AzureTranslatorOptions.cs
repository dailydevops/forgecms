namespace NetEvolve.ForgeCMS.Translation.Azure;

using Microsoft.Extensions.Options;

/// <summary>Options of the Azure Translator provider, bound from the host configuration section <c>ForgeCms:Translation:Azure</c>.</summary>
public sealed class AzureTranslatorOptions
{
    /// <summary>The configuration section the options are bound from.</summary>
    public const string SectionName = "ForgeCms:Translation:Azure";

    /// <summary>The name of the <see cref="HttpClient"/> the provider uses; the host can configure it through <c>AddHttpClient</c>.</summary>
    public const string HttpClientName = "forgecms-translation-azure";

    /// <summary>Gets or sets the subscription key. It is read from the host configuration only and never logged or put into a failure reason.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Gets or sets the resource region (header <c>Ocp-Apim-Subscription-Region</c>); required by regional and multi-service resources, optional otherwise.</summary>
    public string? Region { get; set; }

    /// <summary>Gets or sets the endpoint of the Translator API. The default is <c>https://api.cognitive.microsofttranslator.com</c>.</summary>
    public Uri Endpoint { get; set; } = new("https://api.cognitive.microsofttranslator.com");

    /// <summary>Gets or sets the time one request may take. The default is 30 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}
