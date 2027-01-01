namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Uploads;

/// <summary>The upload check with default options and no scanner, for an import service built by hand.</summary>
internal static class ImportValidators
{
    public static UploadValidator Default { get; } =
        new(Options.Create(new ForgeCmsOptions()), NullLogger<UploadValidator>.Instance, []);
}
