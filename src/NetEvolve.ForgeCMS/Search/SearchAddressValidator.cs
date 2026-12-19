namespace NetEvolve.ForgeCMS.Search;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Checks the search address when the host starts: a wrong value is an error of the host code.</summary>
internal sealed class SearchAddressValidator(IOptions<ForgeCmsOptions> options, ReservedPathPolicy reserved)
    : IValidateOptions<SearchAddressCheck>
{
    public ValidateOptionsResult Validate(string? name, SearchAddressCheck check)
    {
        var address = options.Value.Search.Address;
        if (SearchAddresses.Validate(address) is { } reason)
        {
            return ValidateOptionsResult.Fail($"The search address '{LogText.Clean(address)}' is invalid: {reason}.");
        }

        return reserved.IsReserved(address)
            ? ValidateOptionsResult.Fail($"The search address '{address}' lies on a reserved prefix.")
            : ValidateOptionsResult.Success;
    }
}
