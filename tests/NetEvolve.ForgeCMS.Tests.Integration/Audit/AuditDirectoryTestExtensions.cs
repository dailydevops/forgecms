namespace NetEvolve.ForgeCMS.Tests.Integration.Audit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;

/// <summary>Gives a host a unique temporary audit directory that is removed (best effort) when the host is disposed.</summary>
internal static class AuditDirectoryTestExtensions
{
    internal static IForgeCmsBuilder UseTempAuditDirectory(this IForgeCmsBuilder builder)
    {
        _ = builder.Services.AddSingleton<IConfigureOptions<ForgeCmsOptions>>(_ => new TempAuditDirectory());
        return builder;
    }

    private sealed class TempAuditDirectory : IConfigureOptions<ForgeCmsOptions>, IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            "forgecms-audit-" + Guid.NewGuid().ToString("N")
        );

        public void Configure(ForgeCmsOptions options) => options.Audit.DataDirectory ??= _path;

        public void Dispose()
        {
            try
            {
                Directory.Delete(_path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort: the directory may not exist or may still be locked.
            }
        }
    }
}
