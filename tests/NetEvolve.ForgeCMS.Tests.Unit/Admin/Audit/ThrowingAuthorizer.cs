namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Audit;

using NetEvolve.ForgeCMS.Abstractions.Authorization;

/// <summary>An authorizer that fails for every question.</summary>
internal sealed class ThrowingAuthorizer : ICmsAuthorizer
{
    public ValueTask<bool> HasPermissionAsync(CmsActor actor, CmsRight permission, CancellationToken ct) =>
        throw new InvalidOperationException("authorizer-secret");
}
