namespace NetEvolve.ForgeCMS.Migration;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Migration;

internal sealed class MigrationRegistryValidator(IEnumerable<MigrationStoreRegistration> registrations)
    : IValidateOptions<MigrationRegistryOptions>
{
    public ValidateOptionsResult Validate(string? name, MigrationRegistryOptions options)
    {
        var errors = MigrationStoreRegistry.Validate(registrations);
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
