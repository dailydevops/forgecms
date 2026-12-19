namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Shell;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>A page that demands a right.</summary>
[RequiresAdminRight(CmsRight.ManageSettings)]
public sealed class GateProtectedPage : ComponentBase;
