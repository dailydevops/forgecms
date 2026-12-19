namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Authorization;

using System.Security.Claims;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.Pulse.Extensibility;

/// <summary>The built-in admin actor and authorizer with the real command handlers, no test authorizer involved.</summary>
public class AdminActorTests
{
    // The full registration (AddForgeCmsAdmin) cannot render components in bUnit; the render test registers the same
    // two services the registration adds.
    private static BunitContext NewContext(InMemoryContentStore store, bool full = true)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = context
            .Services.AddLogging()
            .AddSingleton<IContentStore>(store)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<
                NetEvolve.ForgeCMS.Abstractions.Configuration.ISiteConfigurationProvider,
                FakeSiteConfigurationProvider
            >()
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Markdown.IMarkdownRenderer, EchoMarkdownRenderer>()
            .AddForgeCms()
            .UseTempAuditDirectory();
        if (full)
        {
            _ = context.Services.AddForgeCmsAdmin(o =>
            {
                o.RequirePolicy(p => p.RequireClaim("role", "cms-admin"));
                o.MapRoles("role", "cms-admin", NetEvolve.ForgeCMS.Admin.Roles.AdminRole.Admin);
            });
        }
        else
        {
            _ = context
                .Services.AddLocalization()
                .AddOptions<ForgeCmsAdminOptions>()
                .Configure(o =>
                {
                    o.RequirePolicy(p => p.RequireClaim("role", "cms-admin"));
                    o.MapRoles("role", "cms-admin", NetEvolve.ForgeCMS.Admin.Roles.AdminRole.Admin);
                });
            _ = context
                .Services.AddSingleton<ICmsAuthorizer, AdminAuthorizer>()
                .AddScoped<ICurrentActorService, AdminActorService>();
        }

        return context;
    }

    // The real authorization services evaluate the admin policy; only the authentication state is fixed. bUnit
    // pre-registers placeholders for both services, so the last registration must win.
    private static void SignIn(BunitContext context, params Claim[] claims) =>
        context
            .Services.AddAuthorizationCore()
            .AddSingleton<IAuthorizationService, DefaultAuthorizationService>()
            .AddSingleton<AuthenticationStateProvider>(new FixedState(claims));

    private sealed class FixedState(Claim[] claims) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(
                new AuthenticationState(
                    new ClaimsPrincipal(claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(claims, "test"))
                )
            );
    }

    private static ContentItem Item() =>
        new()
        {
            Id = ContentId.New(),
            Collection = "blog",
            Path = new ContentPath("blog/a.md"),
            Title = "A",
        };

    [Test]
    public async Task EditPage_WithAuthenticatedAdminState_SavesThroughTheRealHandlers()
    {
        var store = new InMemoryContentStore();
        using var context = NewContext(store, full: false);
        SignIn(context, new Claim("sub", "dev-user"), new Claim("role", "cms-admin"));
        var cut = context.Render<ContentEditPage>(p =>
            p.Add(c => c.Collection, "blog").Add(c => c.PreviewDebounce, TimeSpan.Zero)
        );
        await cut.Find("#title").InputAsync(new() { Value = "First" });
        await cut.Find("#slug").InputAsync(new() { Value = "first" });

        await cut.FindAll("button").Single(b => b.TextContent == "Save").ClickAsync();

        var saved = await store.GetAsync(new ContentPath("blog/first.md"), default);
        _ = await Assert.That(saved).IsNotNull();
        _ = await Assert.That(saved!.OwnerId).IsEqualTo("dev-user");
    }

    [Test]
    public async Task Actor_ForUserWithoutSubjectIdentifier_IsRefused()
    {
        var store = new InMemoryContentStore();
        using var context = NewContext(store);
        SignIn(context, new Claim("role", "cms-admin"));
        using var scope = context.Services.CreateScope();

        _ = await Assert
            .That(async () =>
                await scope
                    .ServiceProvider.GetRequiredService<IMediator>()
                    .SendAsync<SaveContent, ContentItem>(new SaveContent(Item(), null), default)
            )
            .Throws<PermissionDeniedException>();
    }

    [Test]
    public async Task Actor_ForUnauthenticatedState_IsNull()
    {
        using var context = NewContext(new InMemoryContentStore());
        SignIn(context);
        using var scope = context.Services.CreateScope();

        var actor = await scope.ServiceProvider.GetRequiredService<ICurrentActorService>().GetActorAsync(default);

        _ = await Assert.That(actor).IsNull();
    }
}
