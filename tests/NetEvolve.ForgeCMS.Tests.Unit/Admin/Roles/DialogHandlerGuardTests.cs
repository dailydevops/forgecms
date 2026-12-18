namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Admin.Content;

/// <summary>Defense in depth: a dialog handler reached by a crafted call while its dialog is closed does nothing.</summary>
public class DialogHandlerGuardTests
{
    [Test]
    [Arguments("OverwriteAsync")]
    [Arguments("ReloadAsync")]
    [Arguments("ConfirmWarningsAsync")]
    [Arguments("Discard")]
    public async Task NoDialogOpen_HandlerChangesNothing(string handler)
    {
        using var host = new RoleHost(RoleHost.AdminClaim, "admin-1");
        _ = await host.SeedAsync("post", "admin-1");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.Path, "blog/post.md").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        await cut.Find("#title").InputAsync(new ChangeEventArgs { Value = "Edited" });
        var before = await host.Store.GetAsync(new("blog/post.md"), default);
        var markup = cut.Markup;
        var url = host.Context.Services.GetRequiredService<NavigationManager>().Uri;

        var method = typeof(ContentEditPage).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;
        await cut.InvokeAsync(async () =>
        {
            if (method.Invoke(cut.Instance, null) is Task task)
            {
                await task;
            }
        });

        var after = await host.Store.GetAsync(new("blog/post.md"), default);
        _ = await Assert.That(after!.Version).IsEqualTo(before!.Version);
        _ = await Assert.That(after.Title).IsEqualTo(before.Title);
        _ = await Assert.That(cut.Markup).IsEqualTo(markup);
        _ = await Assert.That(host.Context.Services.GetRequiredService<NavigationManager>().Uri).IsEqualTo(url);
    }
}
