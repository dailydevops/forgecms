namespace NetEvolve.ForgeCMS.Abstractions.Templates;

using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

/// <summary>
/// Model of <see cref="ConsentPlaceholder"/>. The placeholder shows the provider and a button; no request goes to a third party before the click.
/// </summary>
/// <remarks>
/// Contract for components: render the <see cref="Settings"/> as <c>data-*</c> attributes of the element that carries
/// <see cref="LoaderUrl"/> as <c>data-loader</c>, and never output a third-party address other than <see cref="PrivacyPolicyUrl"/>.
/// </remarks>
public sealed partial record ConsentPlaceholderModel : ForgeModel
{
    /// <summary>The largest number of settings.</summary>
    public const int MaxSettings = 16;

    /// <summary>The longest setting value in characters.</summary>
    public const int MaxSettingValueLength = 256;

    private readonly string _providerId = null!;
    private readonly Uri _loaderUrl = null!;
    private readonly IReadOnlyDictionary<string, string> _settings = ReadOnlyDictionary<string, string>.Empty;
    private readonly Uri? _privacyPolicyUrl;

    /// <summary>Initializes a new instance of the <see cref="ConsentPlaceholderModel"/> class.</summary>
    /// <param name="providerId">The provider id: lower-case letters, digits and hyphens, 1 to 32 characters, starting with a letter or digit.</param>
    /// <param name="providerName">The visible provider name.</param>
    /// <param name="loaderUrl">The plugin's same-origin loader script: site-relative, one leading slash, no <c>//</c>, backslash or control character.</param>
    /// <param name="settings">Settings the loader reads; names match <c>data-[a-z0-9-]{1,48}</c>, at most <see cref="MaxSettings"/> entries, values at most <see cref="MaxSettingValueLength"/> characters.</param>
    /// <param name="privacyPolicyUrl">The privacy policy, absolute <c>http</c> or <c>https</c> or site-relative, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">A value violates its rule.</exception>
    public ConsentPlaceholderModel(
        string providerId,
        string providerName,
        Uri loaderUrl,
        IReadOnlyDictionary<string, string>? settings = null,
        Uri? privacyPolicyUrl = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);
        ProviderId = providerId;
        ProviderName = providerName;
        LoaderUrl = loaderUrl;
        Settings = settings ?? ReadOnlyDictionary<string, string>.Empty;
        PrivacyPolicyUrl = privacyPolicyUrl;
    }

    /// <summary>Gets the provider id.</summary>
    public string ProviderId
    {
        get => _providerId;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _providerId = ProviderIdPattern().IsMatch(value)
                ? value
                : throw new ArgumentException("The provider id is invalid.", nameof(value));
        }
    }

    /// <summary>Gets the visible provider name.</summary>
    public string ProviderName { get; init; }

    /// <summary>Gets the site-relative address of the plugin's loader script.</summary>
    public Uri LoaderUrl
    {
        get => _loaderUrl;
        init => _loaderUrl = ContractGuard.SiteRelative(value, nameof(value));
    }

    /// <summary>Gets the settings, a validated copy.</summary>
    public IReadOnlyDictionary<string, string> Settings
    {
        get => _settings;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count > MaxSettings)
            {
                throw new ArgumentException($"At most {MaxSettings} settings are allowed.", nameof(value));
            }

            foreach (var (name, text) in value)
            {
                if (!SettingNamePattern().IsMatch(name))
                {
                    throw new ArgumentException($"The setting name '{name}' is invalid.", nameof(value));
                }

                if (text is null || text.Length > MaxSettingValueLength)
                {
                    throw new ArgumentException(
                        $"The value of setting '{name}' is missing or longer than {MaxSettingValueLength} characters.",
                        nameof(value)
                    );
                }
            }

            _settings = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(value));
        }
    }

    /// <summary>Gets the privacy policy address, or <see langword="null"/>.</summary>
    public Uri? PrivacyPolicyUrl
    {
        get => _privacyPolicyUrl;
        init =>
            _privacyPolicyUrl =
                value is null ? null
                : value.IsAbsoluteUri ? ContractGuard.HttpAbsolute(value, nameof(value))
                : ContractGuard.SiteRelative(value, nameof(value));
    }

    /// <summary>Gets an optional description as plain text, or <see langword="null"/>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the page language as a BCP 47 tag (for example <c>de-AT</c>) for the visitor texts, or <see langword="null"/> for English.</summary>
    public string? Language { get; init; }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProviderIdPattern();

    [GeneratedRegex("^data-[a-z0-9-]{1,48}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex SettingNamePattern();
}
