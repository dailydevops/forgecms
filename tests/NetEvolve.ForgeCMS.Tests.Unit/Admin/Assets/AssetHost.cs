namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;
using NetEvolve.ForgeCMS.Tests.Unit.Uploads;

/// <summary>The role host plus the asset actions of the admin and a way to fix the upload limit.</summary>
internal sealed class AssetHost : IDisposable
{
    public static readonly byte[] Png = UploadSamples.Png.Bytes;

    public AssetHost(string? role, string subject = "author-1", long? limit = null)
    {
        Roles = new RoleHost(role, subject);
        if (limit is { } max)
        {
            // The real registration: the core limit and the number the admin reads come from the same option.
            _ = Roles.Context.Services.Configure<ForgeCmsOptions>(o => o.Uploads.MaxBytes = max);
        }

        _ = Roles.Context.Services.AddForgeAdminAssets();
    }

    public RoleHost Roles { get; }

    public void RemoveLimits() => Roles.Context.Services.RemoveAll<IUploadLimits>();

    public (AssetActions Actions, IServiceScope Scope) Actions()
    {
        var scope = Roles.Context.Services.CreateScope();
        return (scope.ServiceProvider.GetRequiredService<AssetActions>(), scope);
    }

    public async Task<IReadOnlyList<string>> StoredPathsAsync() =>
        [.. (await Roles.Assets.ListAsync(new AssetQuery(1000), default)).Items.Select(i => i.Path.Value)];

    public static Func<long, Stream> Open(byte[] bytes) => _ => new MemoryStream(bytes, false);

    public void Dispose() => Roles.Dispose();
}
