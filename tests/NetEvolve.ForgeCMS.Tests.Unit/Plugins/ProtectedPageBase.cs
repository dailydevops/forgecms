namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins;

using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Carries the attribute.</summary>
[RequiresAdminRight(CmsRight.ManageSettings)]
public class ProtectedPageBase;
