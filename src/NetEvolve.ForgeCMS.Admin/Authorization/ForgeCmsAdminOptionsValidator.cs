namespace NetEvolve.ForgeCMS.Admin.Authorization;

using Microsoft.Extensions.Options;

internal sealed class ForgeCmsAdminOptionsValidator : IValidateOptions<ForgeCmsAdminOptions>
{
    public ValidateOptionsResult Validate(string? name, ForgeCmsAdminOptions options) =>
        options.Policy is null
            ? ValidateOptionsResult.Fail(
                "ForgeCmsAdminOptions.RequirePolicy must be called: the admin is fail-closed and has no default policy."
            )
            : ValidateOptionsResult.Success;
}
