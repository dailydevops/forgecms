namespace NetEvolve.ForgeCMS.Feeds;

using Microsoft.Extensions.Options;

/// <summary>Checks the feed option when the host starts: a wrong value is an error of the host code.</summary>
internal sealed class FeedOptionsValidator : IValidateOptions<ForgeCmsOptions>
{
    internal const int MinEntries = 1;
    internal const int MaxEntries = 100;

    public ValidateOptionsResult Validate(string? name, ForgeCmsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.FeedEntryCount is < MinEntries or > MaxEntries
            ? ValidateOptionsResult.Fail($"FeedEntryCount must be between {MinEntries} and {MaxEntries}.")
            : ValidateOptionsResult.Success;
    }
}
