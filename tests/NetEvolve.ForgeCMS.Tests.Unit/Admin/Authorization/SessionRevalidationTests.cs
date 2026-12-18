namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Authorization;

using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.Pulse.Extensibility;
using Host = RevalidationHost;

/// <summary>
/// The revalidation of an open circuit with a controllable clock, decided through the real command path of the core (mediator,
/// actor service, role authorizer). The end of a real circuit and a reconnect are not covered: they need a browser.
/// </summary>
public class SessionRevalidationTests
{
    private static ContentItem Item(string path = "blog/new.md") =>
        new()
        {
            Id = ContentId.New(),
            Collection = "blog",
            Path = new ContentPath(path),
            Title = "T",
            Draft = true,
        };

    private static async Task<bool> Allowed(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (PermissionDeniedException)
        {
            return false;
        }
    }

    private static Task<bool> CanCreateDraft(IServiceProvider scope, string path = "blog/new.md") =>
        Allowed(async () =>
            _ = await scope
                .GetRequiredService<IMediator>()
                .SendAsync<SaveContent, ContentItem>(new SaveContent(Item(path), null), default)
        );

    private static async Task<bool> CanDelete(Host host, IServiceProvider scope)
    {
        var saved = await host.Store.SaveAsync(
            Item($"blog/{Guid.NewGuid():N}.md") with
            {
                OwnerId = "someone",
            },
            null,
            default
        );
        return await Allowed(() =>
            scope
                .GetRequiredService<IMediator>()
                .SendAsync(new DeleteContent(saved.Path, saved.Version!.Value), default)
        );
    }

    [Test]
    public async Task RoleLoweredByTheValidator_RefusesTheNextCommandAfterOneInterval(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        host.Validator.Handler = (c, _) =>
            ValueTask.FromResult<ClaimsPrincipal?>(Host.Principal(host.Subject, Host.AuthorClaim));
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);
        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsTrue();

        await host.TickAsync(handler, 1, ct);

        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsFalse();
        // The lower role applies; the session is not ended.
        _ = await Assert.That(await CanCreateDraft(scope.ServiceProvider)).IsTrue();
        _ = await Assert.That(scope.ServiceProvider.GetRequiredService<AdminSessionState>().IsRevoked).IsFalse();
    }

    [Test]
    public async Task NothingChanges_BeforeTheIntervalHasPassed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        host.Validator.Handler = (c, _) =>
            ValueTask.FromResult<ClaimsPrincipal?>(Host.Principal(host.Subject, Host.AuthorClaim));
        using var scope = host.Context.Services.CreateScope();
        _ = await Host.OpenAsync(scope.ServiceProvider);

        host.Time.Advance(Host.Interval - TimeSpan.FromSeconds(1));
        await Task.Delay(50, ct);

        _ = await Assert.That(host.Validator.Calls).IsEqualTo(0);
        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsTrue();
    }

    [Test]
    public async Task RoleRaisedByTheValidator_Applies(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AuthorClaim);
        host.Validator.Handler = (c, _) =>
            ValueTask.FromResult<ClaimsPrincipal?>(Host.Principal(host.Subject, Host.AdminClaim));
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);
        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsFalse();

        await host.TickAsync(handler, 1, ct);

        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsTrue();
    }

    [Test]
    public async Task EveryInterval_ValidatesAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        await host.TickAsync(handler, 1, ct);
        await host.TickAsync(handler, 2, ct);

        _ = await Assert.That(host.Validator.Calls).IsEqualTo(2);
        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsTrue();
    }

    [Test]
    public async Task StateChangeDuringTheInterval_DoesNotPostponeTheTick(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        host.Time.Advance(Host.Interval / 2);
        ((Host.SettableState)host.State).Replace(Host.Principal(host.Subject, Host.AdminClaim));
        host.Time.Advance(Host.Interval / 2);
        await Host.WaitForAsync(() => handler.CompletedChecks >= 1, ct);

        _ = await Assert.That(host.Validator.Calls).IsEqualTo(1);
    }

    private static Func<ClaimsPrincipal, CancellationToken, ValueTask<ClaimsPrincipal?>> Make(string kind, Host h) =>
        kind switch
        {
            "null" => (_, _) => ValueTask.FromResult<ClaimsPrincipal?>(null),
            "exception" => (_, _) => throw new InvalidOperationException("secret-detail"),
            "subject-change" => (_, _) =>
                ValueTask.FromResult<ClaimsPrincipal?>(Host.Principal("someone-else", Host.AdminClaim)),
            "policy-failure" => (_, _) =>
                ValueTask.FromResult<ClaimsPrincipal?>(Host.Principal(h.Subject, "unrelated")),
            "missing-role" => (_, _) =>
                ValueTask.FromResult<ClaimsPrincipal?>(Host.Principal(h.Subject, Host.ViewerClaim)),
            "no-subject" => (_, _) =>
                ValueTask.FromResult<ClaimsPrincipal?>(
                    new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", Host.AdminClaim)], "test"))
                ),
            _ => (_, _) => ValueTask.FromResult<ClaimsPrincipal?>(new ClaimsPrincipal(new ClaimsIdentity())),
        };

    [Test]
    [Arguments("null")]
    [Arguments("exception")]
    [Arguments("subject-change")]
    [Arguments("policy-failure")]
    [Arguments("missing-role")]
    [Arguments("no-subject")]
    [Arguments("anonymous")]
    public async Task FailedValidation_RevokesTheSession(string kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        host.Validator.Handler = Make(kind, host);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);
        _ = await Assert.That(await CanCreateDraft(scope.ServiceProvider)).IsTrue();

        await host.TickAsync(handler, 1, ct);

        await AssertRevoked(host, scope.ServiceProvider);
        // The anonymous state was set where the provider allows it.
        var user = (await host.State.GetAuthenticationStateAsync()).User;
        _ = await Assert.That(user.Identity?.IsAuthenticated == true).IsFalse();
    }

    private static async Task AssertRevoked(Host host, IServiceProvider scope)
    {
        _ = await Assert.That(scope.GetRequiredService<AdminSessionState>().IsRevoked).IsTrue();
        _ = await Assert.That(await CanCreateDraft(scope, "blog/after.md")).IsFalse();
        _ = await Assert.That(await CanDelete(host, scope)).IsFalse();
        _ = await Assert.That(await scope.GetRequiredService<ICurrentActorService>().GetActorAsync(default)).IsNull();
        var authorizer = scope.GetRequiredService<ICmsAuthorizer>();
        _ = await Assert
            .That(await authorizer.HasPermissionAsync(new CmsActor(host.Subject), CmsRight.CreateDraft, default))
            .IsFalse();
    }

    [Test]
    public async Task ValidatorThatIgnoresItsToken_IsCutOffAfterThirtySeconds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        host.Validator.Handler = (_, _) =>
            new ValueTask<ClaimsPrincipal?>(new TaskCompletionSource<ClaimsPrincipal?>().Task);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        host.Time.Advance(Host.Interval);
        await Host.WaitForAsync(() => host.Validator.Calls == 1, ct);
        host.Time.Advance(TimeSpan.FromSeconds(29));
        await Task.Delay(50, ct);
        _ = await Assert.That(scope.ServiceProvider.GetRequiredService<AdminSessionState>().IsRevoked).IsFalse();
        host.Time.Advance(TimeSpan.FromSeconds(1));
        await Host.WaitForAsync(() => handler.CompletedChecks >= 1, ct);

        await AssertRevoked(host, scope.ServiceProvider);
    }

    [Test]
    public async Task ValidatorThatHonorsItsToken_ReceivesTheCancellationAtThirtySeconds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        CancellationToken seen = default;
        host.Validator.Handler = async (_, ct) =>
        {
            seen = ct;
            await Task.Delay(Timeout.Infinite, ct);
            return null;
        };
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        host.Time.Advance(Host.Interval);
        await Host.WaitForAsync(() => host.Validator.Calls == 1, ct);
        host.Time.Advance(TimeSpan.FromSeconds(30));
        await Host.WaitForAsync(() => handler.CompletedChecks >= 1, ct);

        _ = await Assert.That(seen.IsCancellationRequested).IsTrue();
        await AssertRevoked(host, scope.ServiceProvider);
    }

    [Test]
    public async Task ProviderWithoutTheHostSetter_CannotApplyAPrincipal_AndRevokes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim, settableState: false);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        await host.TickAsync(handler, 1, ct);

        await AssertRevoked(host, scope.ServiceProvider);
    }

    [Test]
    public async Task Revoked_StaysRevoked_EvenWhenTheStateIsRestored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        host.Validator.Handler = (_, _) => ValueTask.FromResult<ClaimsPrincipal?>(null);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);
        await host.TickAsync(handler, 1, ct);

        ((Host.SettableState)host.State).Replace(Host.Principal(host.Subject, Host.AdminClaim));
        host.Time.Advance(Host.Interval);
        await Task.Delay(50, ct);

        await AssertRevoked(host, scope.ServiceProvider);
        _ = await Assert.That(host.Validator.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task NoValidatorRegistered_RunsNoLoop_AndChangesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim, withValidator: false);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        host.Time.Advance(Host.Interval * 3);
        await Task.Delay(50, ct);

        _ = await Assert.That(handler.IsRunning).IsFalse();
        _ = await Assert.That(handler.CompletedChecks).IsEqualTo(0);
        _ = await Assert.That(host.Validator.Calls).IsEqualTo(0);
        _ = await Assert.That(await CanDelete(host, scope.ServiceProvider)).IsTrue();
    }

    [Test]
    public async Task ClosingTheCircuit_StopsTheLoop(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        await handler.OnCircuitClosedAsync(null!, default);
        host.Time.Advance(Host.Interval * 2);
        await Task.Delay(50, ct);

        _ = await Assert.That(handler.IsRunning).IsFalse();
        _ = await Assert.That(host.Validator.Calls).IsEqualTo(0);
    }

    [Test]
    public async Task DisposingTheScope_StopsTheLoop(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        scope.Dispose();
        host.Time.Advance(Host.Interval * 2);
        await Task.Delay(50, ct);

        _ = await Assert.That(host.Validator.Calls).IsEqualTo(0);
        _ = await Assert.That(handler.IsRunning).IsFalse();
    }

    [Test]
    public async Task OpeningTwice_StartsOneLoop(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);
        await handler.OnCircuitOpenedAsync(null!, default);

        await host.TickAsync(handler, 1, ct);

        _ = await Assert.That(host.Validator.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task Revocation_NeverLogsTheValidatorMessage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var host = new Host(Host.AdminClaim);
        using var sink = new CapturingLoggerProvider();
        _ = host.Context.Services.AddLogging(b => b.AddProvider(sink));
        host.Validator.Handler = (_, _) => throw new InvalidOperationException("secret-detail");
        using var scope = host.Context.Services.CreateScope();
        var handler = await Host.OpenAsync(scope.ServiceProvider);

        await host.TickAsync(handler, 1, ct);

        _ = await Assert.That(sink.Text).Contains("InvalidOperationException");
        _ = await Assert.That(sink.Text).DoesNotContain("secret-detail");
    }

    private sealed class CapturingLoggerProvider : Microsoft.Extensions.Logging.ILoggerProvider
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _lines = new();

        public string Text => string.Join('\n', _lines);

        public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Sink(_lines);

        public void Dispose() { }

        private sealed class Sink(System.Collections.Concurrent.ConcurrentQueue<string> lines)
            : Microsoft.Extensions.Logging.ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

            public void Log<TState>(
                Microsoft.Extensions.Logging.LogLevel logLevel,
                Microsoft.Extensions.Logging.EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter
            ) =>
                lines.Enqueue(
                    formatter(state, exception) + (exception is null ? string.Empty : " EXC:" + exception.Message)
                );
        }
    }
}
