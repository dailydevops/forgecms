namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

using System.Reflection;
using Bunit;
using NetEvolve.ForgeCMS.Admin.Content;

/// <summary>Defense in depth: a handler of a read-only form that is reached anyway (a crafted call) does nothing.</summary>
public class ReadOnlyHandlerGuardTests
{
    private const string Me = "author-1";

    private static async Task Invoke(IRenderedComponent<ContentEditPage> cut, string name)
    {
        var method = typeof(ContentEditPage).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
        await cut.InvokeAsync(async () =>
        {
            if (method.Invoke(cut.Instance, null) is Task task)
            {
                await task;
            }
        });
    }

    [Test]
    [Arguments("SaveCoreAsync")]
    [Arguments("OverwriteAsync")]
    [Arguments("AskDelete")]
    [Arguments("DeleteAsync")]
    public async Task ForeignItem_AsAuthor_HandlerChangesNothing(string handler)
    {
        using var host = new RoleHost(RoleHost.AuthorClaim, Me);
        _ = await host.SeedAsync("foreign", "other-2");
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog")
                .Add(c => c.Path, "blog/foreign.md")
                .Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        var before = await host.Store.GetAsync(new("blog/foreign.md"), default);

        await Invoke(cut, handler);

        var after = await host.Store.GetAsync(new("blog/foreign.md"), default);
        _ = await Assert.That(after).IsNotNull();
        _ = await Assert.That(after!.Version).IsEqualTo(before!.Version);
        _ = await Assert.That(cut.Markup).Contains("read-only");
        _ = await Assert.That(cut.FindAll("[role=alertdialog],[role=dialog]")).IsEmpty();
    }

    [Test]
    [Arguments("AskDelete")]
    [Arguments("DeleteAsync")]
    public async Task UnknownItem_DeleteHandlers_DoNothing(string handler)
    {
        using var host = new RoleHost(RoleHost.AdminClaim, Me);
        var cut = host.Context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog")
                .Add(c => c.Path, "blog/missing.md")
                .Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );

        await Invoke(cut, handler);

        _ = await Assert.That(cut.Markup).Contains("Content item not found.");
    }
}
