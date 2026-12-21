namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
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

        await app
            .ResourceNotifications.WaitForResourceAsync(resource, KnownResourceStates.Running, cancellationToken)
            .ConfigureAwait(false);
        var address = new Uri(app.GetEndpoint(resource, "http").ToString());
        using var client = new HttpClient();
        var ready = await E2ESite
            .EventuallyAsync(
                async () =>
                {
                    try
                    {
                        using var response = await client.GetAsync(address, cancellationToken).ConfigureAwait(false);
                        return response.IsSuccessStatusCode;
                    }
                    catch (HttpRequestException)
                    {
                        return false;
                    }
                },
                TimeSpan.FromMinutes(2),
                cancellationToken
            )
            .ConfigureAwait(false);
        return ready
            ? address
            : throw new TimeoutException($"The Nu HTML Checker at {address} did not answer within 2 minutes.");
    }

    public ValueTask DisposeAsync() => _site.DisposeAsync();
}
