namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Authorization;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.Pulse.Extensibility;

public class AdminCommandActorTests
{
    [Test]
    public async Task Command_InPlainScopeOfTheRealAdminHost_IsRefusedBecauseNoActorIsAvailable(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new InMemoryContentStore();
        var builder = WebApplication.CreateBuilder();
        _ = builder
            .Services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null);
        _ = builder
            .Services.AddLogging()
            .AddSingleton<IContentStore>(store)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddForgeCms()
            .UseTempAuditDirectory();
        _ = builder.Services.AddForgeCmsAdmin(AdminHost.RequireAdminRole);
        await using var app = builder.Build();
        // Not started: the start check wants a theme, and the test only needs the services of a plain scope.
        using var scope = app.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "blog",
            Path = new ContentPath("blog/a.md"),
            Title = "A",
        };

        _ = await Assert
            .That(async () =>
                await mediator.SendAsync<SaveContent, ContentItem>(new SaveContent(item, null), cancellationToken)
            )
            .Throws<PermissionDeniedException>();
        _ = await Assert.That(await store.GetAsync(item.Path, cancellationToken)).IsNull();
    }
}
