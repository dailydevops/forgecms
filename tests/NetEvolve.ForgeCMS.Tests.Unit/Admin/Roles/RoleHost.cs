namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

using System.Security.Claims;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

/// <summary>
/// The admin as registered by <c>AddForgeCmsAdmin</c> (the role authorizer, the actor service, the entry policy) with the
/// real command handlers, an in-memory store and an authentication state a test can replace. No test authorizer is involved.
/// </summary>
internal sealed class RoleHost : IDisposable
{
    public const string AuthorClaim = "cms-author";
    public const string EditorClaim = "cms-editor";
    public const string AdminClaim = "cms-admin";

    /// <summary>Passes the host policy but maps to no role.</summary>
    public const string ViewerClaim = "cms-viewer";

    public RoleHost(string? roleClaim, string subject = "author-1")
    {
        State = new MutableState(
            roleClaim is null ? [new Claim("sub", subject)] : [new Claim("sub", subject), new Claim("role", roleClaim)]
        );
        Context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = Context
            .Services.AddLogging()
            .AddSingleton<IContentStore>(Store)
            .AddSingleton<NetEvolve.ForgeCMS.Abstractions.Routing.IContentRouteIndex>(
                new NetEvolve.ForgeCMS.Tests.Contracts.Routing.InMemoryContentRouteIndex([], [])
            )
            .AddSingleton<IAssetStore>(Assets)
            .AddSingleton<ISiteConfigurationProvider, FakeSiteConfigurationProvider>()
            .AddSingleton<IMarkdownRenderer, EchoMarkdownRenderer>()
            .AddForgeCms()
            .UseTempAuditDirectory();
        _ = Context
            .Services.AddLocalization()
            .AddOptions<ForgeCmsAdminOptions>()
            .Configure(o =>
            {
                o.RequirePolicy(p => p.RequireClaim("role", AuthorClaim, EditorClaim, AdminClaim, ViewerClaim));
                o.MapRoles("role", AuthorClaim, AdminRole.Author);
                o.MapRoles("role", EditorClaim, AdminRole.Editor);
                o.MapRoles("role", AdminClaim, AdminRole.Admin);
            });
        // bUnit pre-registers placeholders for both services, so the last registration wins.
        _ = Context
            .Services.AddAuthorizationCore()
            .AddSingleton<IAuthorizationService, DefaultAuthorizationService>()
            .AddSingleton<AuthenticationStateProvider>(State)
            .AddScoped<ICmsAuthorizer, AdminAuthorizer>()
            .AddScoped<ICurrentActorService, AdminActorService>();
    }

    public BunitContext Context { get; } = new();

    public InMemoryContentStore Store { get; } = new();

    public InMemoryAssetStore Assets { get; } = new();

    public MutableState State { get; }

    public async Task<ContentItem> SeedAsync(
        string slug,
        string? owner,
        bool draft = true,
        IReadOnlyDictionary<string, object?>? metadata = null,
        string path = ""
    )
    {
        var item = new ContentItem
        {
            Id = ContentId.New(),
            Collection = "blog",
            Path = new ContentPath(path.Length > 0 ? path : $"blog/{slug}.md"),
            Title = slug.ToUpperInvariant(),
            Draft = draft,
            Body = "Body",
            Metadata = metadata ?? new Dictionary<string, object?>(),
        };
        // The store takes the owner as given; the handlers (which set it from the actor) are bypassed on purpose.
        return await Store.SaveAsync(item with { OwnerId = owner }, null, default);
    }

    public void Dispose() => Context.Dispose();

    /// <summary>An authentication state the test can replace to simulate a change of roles during a circuit.</summary>
    internal sealed class MutableState(Claim[] claims) : AuthenticationStateProvider
    {
        private Claim[] _claims = claims;

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Current();

        private Task<AuthenticationState> Current() =>
            Task.FromResult(
                new AuthenticationState(
                    new ClaimsPrincipal(
                        _claims.Length == 0 ? new ClaimsIdentity() : new ClaimsIdentity(_claims, "test")
                    )
                )
            );

        public void Replace(string subject, string? roleClaim, bool raise)
        {
            _claims = roleClaim is null
                ? [new Claim("sub", subject)]
                : [new Claim("sub", subject), new Claim("role", roleClaim)];
            if (raise)
            {
                NotifyAuthenticationStateChanged(Current());
            }
        }
    }
}
