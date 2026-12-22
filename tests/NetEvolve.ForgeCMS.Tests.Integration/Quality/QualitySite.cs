namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using System.Globalization;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;
using TUnit.Core.Interfaces;

/// <summary>
/// The sample started through the AppHost in Development (the development sign-in is active) on the synthetic content tree of
/// <see cref="QualityContent"/>. Shared by the test session; also starts the Nu HTML Checker resource on demand.
/// </summary>
public sealed class QualitySite : IAsyncInitializer, IAsyncDisposable
{
    private readonly E2ESite _site = new("Development", QualityContent.Seed);
    private Task<Uri>? _checker;
    private readonly object _checkerLock = new();

    internal Uri Address => _site.Address;

    public Task InitializeAsync() => _site.StartAsync(CancellationToken.None);

    /// <summary>
    /// Starts the explicit-start <c>html-checker</c> resource once and returns its address when it answers. All tests share one start
    /// (also a failed one, so a checker that never comes up fails every test at once) and the start is bounded to 5 minutes.
    /// </summary>
    internal Task<Uri> StartHtmlCheckerAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_checkerLock)
        {
            return (_checker ??= StartCheckerCoreAsync(CancellationToken.None)).WaitAsync(cancellationToken);
        }
    }

    private async Task<Uri> StartCheckerCoreAsync(CancellationToken callerToken)
    {
        callerToken.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        limit.CancelAfter(TimeSpan.FromMinutes(5));
        var cancellationToken = limit.Token;
        const string resource = "html-checker";
        var app = _site.App;
        var result = await app
            .ResourceCommands.ExecuteCommandAsync(resource, KnownResourceCommands.StartCommand, cancellationToken)
            .ConfigureAwait(false);
        if (!result.Success)
        {
            throw new InvalidOperationException(
                $"The Nu HTML Checker did not start: {result.Message}. If the message says the image is not pinned, "
                    + "set the tag and digest in aspire/ForgeCMS.AppHost/Program.cs; if it says Docker is missing, start a container runtime."
            );
        }

        // FailedToStart, Exited and Finished are final: waiting only for Running would burn the whole 5 minutes on a container that never starts.
        string[] states =
        [
            KnownResourceStates.Running,
            KnownResourceStates.FailedToStart,
            KnownResourceStates.Exited,
            KnownResourceStates.Finished,
        ];
        try
        {
            var reached = await app
                .ResourceNotifications.WaitForResourceAsync(resource, states, cancellationToken)
                .ConfigureAwait(false);
            if (reached != KnownResourceStates.Running)
            {
                throw new InvalidOperationException(
                    await DescribeAsync(resource, $"ended in state {reached}").ConfigureAwait(false)
                );
            }
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested && !callerToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                await DescribeAsync(resource, "did not reach Running within 5 minutes").ConfigureAwait(false)
            );
        }

        var address = new Uri(app.GetEndpoint(resource, "http").ToString());
        using var client = new HttpClient();
        var lastAnswer = "no answer";
        var ready = await E2ESite
            .EventuallyAsync(
                async () =>
                {
                    try
                    {
                        using var response = await client.GetAsync(address, cancellationToken).ConfigureAwait(false);
                        lastAnswer = $"HTTP {(int)response.StatusCode}";
                        // The Nu validator answers a bare GET with 400 (it expects a document or a doc parameter); any answer below 500 shows it listens.
                        return (int)response.StatusCode < 500;
                    }
                    catch (HttpRequestException exception)
                    {
                        lastAnswer = exception.GetType().Name + ": " + exception.Message;
                        return false;
                    }
                },
                TimeSpan.FromMinutes(2),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (ready)
        {
            return address;
        }

        var what = $"at {address} did not answer within 2 minutes (last answer: {lastAnswer})";
        throw new TimeoutException(await DescribeAsync(resource, what).ConfigureAwait(false));
    }

    /// <summary>Diagnosis for a checker that never reached Running: its last known state and the tail of its log.</summary>
    private async Task<string> DescribeAsync(string resource, string what)
    {
        var app = _site.App;
        var state = "unknown";
        var properties = "(none)";
        if (app.ResourceNotifications.TryGetCurrentState(resource, out var current))
        {
            var exitCode = current.Snapshot.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "none";
            properties = string.Join("; ", current.Snapshot.Properties.Select(p => $"{p.Name}={p.Value}"));
            state = $"{current.Snapshot.State?.Text ?? "none"} (exit code {exitCode})";
        }

        var lines = new List<string>();
        using var logLimit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await foreach (
                var batch in app
                    .Services.GetRequiredService<ResourceLoggerService>()
                    .GetAllAsync(resource)
                    .WithCancellation(logLimit.Token)
            )
            {
                lines.AddRange(batch.Select(l => l.Content));
            }
        }
        catch (OperationCanceledException)
        {
            // The snapshot is complete once the stream stops delivering; whatever arrived is reported.
        }

        return $"The Nu HTML Checker '{resource}' {what}. Last known state: {state}. Properties: {properties}. "
            + $"Last log lines: {(lines.Count == 0 ? "(none)" : string.Join(" | ", lines.TakeLast(30)))}";
    }

    public ValueTask DisposeAsync() => _site.DisposeAsync();
}
