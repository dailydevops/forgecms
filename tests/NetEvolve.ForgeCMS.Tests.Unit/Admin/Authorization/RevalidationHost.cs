namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Authorization;

using System.Security.Claims;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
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
/// The admin services of the real registration for one circuit scope, the real command handlers, a controllable clock and a
/// controllable host validator. The circuit itself (its end, a reconnect) cannot be simulated here; the handler is opened and closed by hand.
/// </summary>
internal sealed class RevalidationHost : IDisposable
{
    public const string AuthorClaim = "cms-author";
    public const string EditorClaim = "cms-editor";
    public const string AdminClaim = "cms-admin";
    public const string ViewerClaim = "cms-viewer";
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    public RevalidationHost(
        string roleClaim,
        bool withValidator = true,
        bool settableState = true,
        string subject = "user-1"
    )
    {
        Subject = subject;
        State = settableState
            ? new SettableState(Principal(subject, roleClaim))
            : new ReadOnlyState(Principal(subject, roleClaim));
        Context.JSInterop.Mode = JSRuntimeMode.Loose;
        _ = Context
            .Services.AddLogging()
            .AddSingleton<TimeProvider>(Time)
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
                o.SessionRevalidationInterval = Interval;
            });
        _ = Context
            .Services.AddAuthorizationCore()
            .AddSingleton<IAuthorizationService, DefaultAuthorizationService>()
            .AddSingleton<AuthenticationStateProvider>(State)
            .AddScoped<ICmsAuthorizer, AdminAuthorizer>()
            .AddScoped<ICurrentActorService, AdminActorService>();
        _ = Context.Services.AddForgeAdminSession();
        if (withValidator)
        {
            _ = Context.Services.AddSingleton<IAdminSignInValidator>(Validator);
        }
    }

    public string Subject { get; }

    public BunitContext Context { get; } = new();

    public FakeTimeProvider Time { get; } = new();

    public InMemoryContentStore Store { get; } = new();

    public InMemoryAssetStore Assets { get; } = new();

    public ReadOnlyState State { get; }

    public ControlledValidator Validator { get; } = new();

    public static ClaimsPrincipal Principal(string subject, string? roleClaim) =>
        new(
            new ClaimsIdentity(
                roleClaim is null
                    ? [new Claim("sub", subject)]
                    : [new Claim("sub", subject), new Claim("role", roleClaim)],
                "test"
            )
        );

    /// <summary>Opens the circuit handler of the scope the way the framework does at the start of a circuit.</summary>
    public static async Task<AdminSessionRevalidator> OpenAsync(IServiceProvider scope)
    {
        var handler = scope.GetServices<CircuitHandler>().OfType<AdminSessionRevalidator>().Single();
        await handler.OnCircuitOpenedAsync(null!, default);
        return handler;
    }

    /// <summary>Lets one interval pass and waits until the handler finished that many checks.</summary>
    public async Task TickAsync(AdminSessionRevalidator handler, int expectedChecks, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Time.Advance(Interval);
        await WaitForAsync(() => handler.CompletedChecks >= expectedChecks, ct);
    }

    public static async Task WaitForAsync(Func<bool> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException("The condition was not met in time.");
            }

            await Task.Delay(10, ct);
        }
    }

    public void Dispose() => Context.Dispose();

    internal class ReadOnlyState(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        private AuthenticationState _state = new(user);

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(_state);

        protected void Set(AuthenticationState state) => _state = state;
    }

    internal sealed class SettableState(ClaimsPrincipal user)
        : ReadOnlyState(user),
            IHostEnvironmentAuthenticationStateProvider
    {
        public int Sets { get; private set; }

        public void SetAuthenticationState(Task<AuthenticationState> authenticationStateTask)
        {
            Sets++;
            // The admin always passes a completed task, so the state is in place when this returns.
            _ = ApplyAsync(authenticationStateTask, CancellationToken.None);
        }

        private async Task ApplyAsync(Task<AuthenticationState> authenticationStateTask, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var state = await authenticationStateTask.WaitAsync(ct);
            Set(state);
            NotifyAuthenticationStateChanged(Task.FromResult(state));
        }

        /// <summary>A change of the state outside the validation (not a tick).</summary>
        public void Replace(ClaimsPrincipal user) =>
            SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));
    }

    internal sealed class ControlledValidator : IAdminSignInValidator
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public Func<ClaimsPrincipal, CancellationToken, ValueTask<ClaimsPrincipal?>> Handler { get; set; } =
            static (current, _) => ValueTask.FromResult<ClaimsPrincipal?>(current);

        public ValueTask<ClaimsPrincipal?> RevalidateAsync(ClaimsPrincipal current, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = Interlocked.Increment(ref _calls);
            return Handler(current, cancellationToken);
        }
    }
}
