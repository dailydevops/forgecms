namespace NetEvolve.ForgeCMS.Uploads;

using Microsoft.Extensions.Options;

internal sealed class UploadOptionsValidator : IValidateOptions<ForgeCmsOptions>
{
    public ValidateOptionsResult Validate(string? name, ForgeCmsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var uploads = options.Uploads;
        List<string> errors = [];
        if (uploads.MaxBytes is < 1 or > UploadOptions.MaxBytesLimit)
        {
            errors.Add($"Uploads.MaxBytes must be between 1 and {UploadOptions.MaxBytesLimit} bytes.");
        }

        if (uploads.ScannerTimeout <= TimeSpan.Zero || uploads.ScannerTimeout > UploadOptions.ScannerTimeoutLimit)
        {
            errors.Add(
                $"Uploads.ScannerTimeout must be greater than zero and at most {UploadOptions.ScannerTimeoutLimit}."
            );
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
