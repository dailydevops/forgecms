namespace NetEvolve.ForgeCMS.Translation.DeepL;

using Microsoft.Extensions.Options;

internal sealed class DeepLOptionsValidator : IValidateOptions<DeepLOptions>
{
    public ValidateOptionsResult Validate(string? name, DeepLOptions options)
    {
        List<string> failures = [];
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            failures.Add($"{DeepLOptions.SectionName}:ApiKey is required.");
        }

        if (
            options.BaseUrl is not { IsAbsoluteUri: true } url
            || url.Scheme != Uri.UriSchemeHttps
            || url.UserInfo.Length > 0
            || url.Query.Length > 0
            || url.Fragment.Length > 0
        )
        {
            failures.Add(
                $"{DeepLOptions.SectionName}:BaseUrl must be an absolute https address without credentials, query or fragment."
            );
        }

        if (options.Timeout <= TimeSpan.Zero || options.Timeout > TimeSpan.FromMinutes(5))
        {
            failures.Add($"{DeepLOptions.SectionName}:Timeout must be positive and at most five minutes.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
