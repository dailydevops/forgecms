namespace NetEvolve.ForgeCMS.Translation.Azure;

using Microsoft.Extensions.Options;

internal sealed class AzureTranslatorOptionsValidator : IValidateOptions<AzureTranslatorOptions>
{
    public ValidateOptionsResult Validate(string? name, AzureTranslatorOptions options)
    {
        List<string> failures = [];
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            failures.Add($"{AzureTranslatorOptions.SectionName}:ApiKey is required.");
        }

        if (
            options.Region is { } region
            && (region.Length == 0 || !region.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        )
        {
            failures.Add($"{AzureTranslatorOptions.SectionName}:Region must hold letters, digits and '-' only.");
        }

        if (
            options.Endpoint is not { IsAbsoluteUri: true } url
            || url.Scheme != Uri.UriSchemeHttps
            || url.UserInfo.Length > 0
            || url.Query.Length > 0
            || url.Fragment.Length > 0
        )
        {
            failures.Add(
                $"{AzureTranslatorOptions.SectionName}:Endpoint must be an absolute https address without credentials, query or fragment."
            );
        }

        if (options.Timeout <= TimeSpan.Zero || options.Timeout > TimeSpan.FromMinutes(5))
        {
            failures.Add($"{AzureTranslatorOptions.SectionName}:Timeout must be positive and at most five minutes.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
