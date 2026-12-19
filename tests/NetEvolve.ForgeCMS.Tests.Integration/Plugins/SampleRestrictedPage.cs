namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.AspNetCore.Components;

/// <summary>A protected admin page of the sample plugin: it needs <c>ManageSettings</c> (inherited from its base class).</summary>
[Route("/plugins/sample/restricted")]
public sealed class SampleRestrictedPage : RestrictedAdminPageBase;
