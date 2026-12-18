namespace NetEvolve.ForgeCMS.Uploads;

using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;

internal sealed class UploadLimits(IOptions<ForgeCmsOptions> options) : IUploadLimits
{
    public long MaxBytes => options.Value.Uploads.MaxBytes;
}
