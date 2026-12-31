namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// The sample site started through the AppHost with <c>Aspire.Hosting.Testing</c>: its own temporary content root, its own
/// random port and the environment chosen by the test. Disposing stops the process and deletes the content root.
/// </summary>
internal sealed class E2ESite : IAsyncDisposable
{
    private const string Resource = "sample";

    // Each start launches a whole AppHost with its containers, which starves a 2-core runner, so starts are serialized.
    private static readonly SemaphoreSlim StartGate = new(1, 1);

    // Per-test budget for a start once the images are pulled (containers and a process start).
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(3);

    // Budget of the one-time cold start (three image pulls, first HTTP 200). Kept generous because the runner is a loaded 2-core
    // machine; a real hang still fails here, once, with a clear message.
    private static readonly ColdStart WarmUp = new(TimeSpan.FromMinutes(12));

    private readonly ConcurrentQueue<string> _logLines = new();
    private readonly SocketsHttpHandler _handler;
    private readonly string _environment;
    private readonly Action<string>? _seed;
    private readonly IReadOnlyDictionary<string, string> _environmentVariables;
    private DistributedApplication? _app;

    /// <summary>Creates the site description. <paramref name="environment"/> is <c>Development</c> (a dev user is signed in) or <c>Production</c>.</summary>
    internal E2ESite(
        string environment,
        Action<string>? seed = null,
        IReadOnlyDictionary<string, string>? environmentVariables = null
    )
    {
        _environment = environment;
        _environmentVariables = environmentVariables ?? new Dictionary<string, string>();
        _seed = seed;
        _handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
        };
        Client = new HttpClient(_handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
        Base = Path.Combine(Path.GetTempPath(), "forgecms-e2e-" + Guid.NewGuid().ToString("N"));
        Root = Path.Combine(Base, "content");
    }

    /// <summary>The temporary directory of this site; the content root is its <c>content</c> folder, so a file beside it lies outside the root.</summary>
    internal string Base { get; }

    /// <summary>The temporary content root of this site.</summary>
    internal string Root { get; }

    /// <summary>The base address of the running site.</summary>
    internal Uri Address { get; private set; } = new("http://localhost/");

    /// <summary>The running AppHost; only valid after <see cref="StartAsync"/>.</summary>
    internal DistributedApplication App => _app ?? throw new InvalidOperationException("The site is not started.");

    /// <summary>A client that follows no redirect and decompresses nothing.</summary>
    internal HttpClient Client { get; }

    /// <summary>Starts the site and waits until it answers.</summary>
    internal async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SiteContent.WriteDefault(Root);
        _seed?.Invoke(Root);

        await StartGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The first caller pays the cold start under its own budget; the per-test budget starts afterwards.
            await WarmUp.EnsureAsync(WarmUpAsync, cancellationToken).ConfigureAwait(false);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(StartTimeout);
            await StartCoreAsync(timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            _ = StartGate.Release();
        }
    }

    // Runs under the start gate held by the caller: starts a throwaway site so the image pulls happen once.
    private static async Task WarmUpAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var site = new E2ESite("Production");
        await using (site.ConfigureAwait(false))
        {
            SiteContent.WriteDefault(site.Root);
            await site.StartCoreAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Turns the AppHost's own build of the sample into a no-op (<c>dotnet --version</c>). The test project references the
    /// sample and the AppHost, so both are built before the tests run; building them again rewrites <c>bin</c> and <c>obj</c>
    /// of the checkout in the middle of the test run, where that build failed on locked files (issue #600). The resource
    /// stays because the start of the sample waits for it to succeed.
    /// </summary>
    internal static void UseBuiltSample(IDistributedApplicationTestingBuilder builder)
    {
        var build = builder.Resources.OfType<ExecutableResource>().Single(r => r.Name == "__dotnet-project-build");
        _ = builder
            .CreateResourceBuilder(build)
            .WithArgs(context =>
            {
                context.Args.Clear();
                context.Args.Add("--version");
            });
    }

    private async Task StartCoreAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        {
            var entryPoint = Assembly.Load("ForgeCMS.AppHost").EntryPoint!.DeclaringType!;
            var builder = await DistributedApplicationTestingBuilder
                .CreateAsync(entryPoint, token)
                .ConfigureAwait(false);

            _ = builder.Services.AddLogging(l => l.AddProvider(new LineCapture(_logLines)));
            UseBuiltSample(builder);

            // The AppHost declares no endpoint, so the sample would listen on a fixed default port. The test adds a
            // proxied endpoint with a free port and hands the target port to Kestrel. Later WithEnvironment calls win.
            var sample = builder
                .CreateResourceBuilder<DotnetProjectResource>(Resource)
                .WithHttpEndpoint(env: "ASPNETCORE_HTTP_PORTS")
                .WithEnvironment("ASPNETCORE_ENVIRONMENT", _environment)
                .WithEnvironment("ForgeCms__ContentRoot", Root);
            foreach (var (name, value) in _environmentVariables)
            {
                _ = sample.WithEnvironment(name, value);
            }

            _app = await builder.BuildAsync(token).ConfigureAwait(false);
            await _app.StartAsync(token).ConfigureAwait(false);
            Address = new Uri(_app.GetEndpoint(Resource, "http").ToString());
            Client.BaseAddress = Address;
            await WaitUntilServingAsync(Client, token).ConfigureAwait(false);
        }
    }

    internal static async Task WaitUntilServingAsync(HttpClient client, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var response = await client
                    .GetAsync(new Uri("/", UriKind.Relative), cancellationToken)
                    .ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // not listening yet
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The proxy accepted the request, but the site behind it did not listen within the client's timeout (a loaded
                // machine). The caller's token carries the budget of the start and still ends the wait.
            }

            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>GET with the given headers; the response is read completely.</summary>
    internal async Task<HttpResponseMessage> GetAsync(
        string path,
        CancellationToken cancellationToken,
        params (string Name, string Value)[] headers
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        foreach (var (name, value) in headers)
        {
            _ = request.Headers.TryAddWithoutValidation(name, value);
        }

        return await Client
            .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Sends <paramref name="rawTarget"/> unchanged as the request target (HttpClient would normalize it).</summary>
    internal async Task<RawResponse> RawGetAsync(string rawTarget, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(Address.Host, Address.Port, cancellationToken).ConfigureAwait(false);
        var stream = tcp.GetStream();
        var request = $"GET {rawTarget} HTTP/1.1\r\nHost: {Address.Authority}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var text = Encoding.UTF8.GetString(buffer.ToArray());
        var split = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var head = split < 0 ? text : text[..split];
        var body = split < 0 ? string.Empty : text[(split + 4)..];
        var lines = head.Split("\r\n");
        var status =
            lines[0].Length >= 12
                ? int.Parse(lines[0].AsSpan(9, 3), System.Globalization.CultureInfo.InvariantCulture)
                : 0;
        return new RawResponse(status, string.Join("\r\n", lines.Skip(1)), body);
    }

    /// <summary>Polls <paramref name="condition"/> until it holds; fails when it does not within <paramref name="timeout"/>.</summary>
    internal static async Task<bool> EventuallyAsync(
        Func<Task<bool>> condition,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            while (true)
            {
                limit.Token.ThrowIfCancellationRequested();
                if (await condition().ConfigureAwait(false))
                {
                    return true;
                }

                await Task.Delay(200, limit.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Waits until the site has logged a line containing <paramref name="text"/>.</summary>
    internal Task<bool> WaitForLogAsync(string text, TimeSpan timeout, CancellationToken cancellationToken) =>
        EventuallyAsync(
            () => Task.FromResult(_logLines.Any(l => l.Contains(text, StringComparison.Ordinal))),
            timeout,
            cancellationToken
        );

    private static void DeleteRoot(string root)
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // best effort: a temp directory left behind is harmless
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        _handler.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync().ConfigureAwait(false);
        }

        DeleteRoot(Base);
    }
}
