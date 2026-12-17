namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Composition;

/// <summary>The call orders a host author can write for <c>UseRouting</c>, <c>MapForgeCms</c> and <c>MapForgeCmsAdmin</c>.</summary>
public enum CompositionOrder
{
    AdminThenCms,
    CmsThenAdmin,
    UseRoutingAdminCms,
    UseRoutingCmsAdmin,
    AdminUseRoutingCms,
    CmsUseRoutingAdmin,
}
