namespace NetEvolve.ForgeCMS.Translation.AI;

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

internal sealed class AiTranslationOptionsValidator(IServiceProviderIsService serviceProviderIsService)
    : IValidateOptions<AiTranslationOptions>
{
    public ValidateOptionsResult Validate(string? name, AiTranslationOptions options)
    {
        List<string> failures = [];
        if (!serviceProviderIsService.IsService(typeof(IChatClient)))
        {
            failures.Add(
                "No IChatClient is registered; the host must register a chat client for the AI translation provider."
            );
        }

        if (options.MaxBatchCharacters is < 1 or > 1_000_000)
        {
            failures.Add($"{AiTranslationOptions.SectionName}:MaxBatchCharacters must be between 1 and 1,000,000.");
        }

        if (options.ModelId is { } model && string.IsNullOrWhiteSpace(model))
        {
            failures.Add($"{AiTranslationOptions.SectionName}:ModelId must not be blank when set.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
