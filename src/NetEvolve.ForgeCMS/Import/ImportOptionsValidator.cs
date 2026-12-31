namespace NetEvolve.ForgeCMS.Import;

using Microsoft.Extensions.Options;

internal sealed class ImportOptionsValidator : IValidateOptions<ForgeCmsOptions>
{
    public ValidateOptionsResult Validate(string? name, ForgeCmsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Import.MaxUploadBytes is < 1 or > ImportOptions.MaxUploadBytesLimit
            ? ValidateOptionsResult.Fail(
                $"Import.MaxUploadBytes must be between 1 and {ImportOptions.MaxUploadBytesLimit} bytes."
            )
            : ValidateOptionsResult.Success;
    }
}
