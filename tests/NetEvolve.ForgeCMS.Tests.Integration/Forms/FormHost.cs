namespace NetEvolve.ForgeCMS.Tests.Integration.Forms;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>A test host with the contact form on <c>/contact</c> and a browser-like session that keeps cookies.</summary>
internal sealed class FormHost : IAsyncDisposable
{
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    private FormHost(RoutingHost host, RecordingEventHandler<FormSubmitted> events)
    {
        Host = host;
        Events = events;
        Server = (TestServer)host.Services.GetRequiredService<IServer>();
    }

    internal RoutingHost Host { get; }

    internal RecordingEventHandler<FormSubmitted> Events { get; }

    private TestServer Server { get; }

    internal static readonly (string, string)[] Valid =
    [
        ("Name", "Ada Example"),
        ("Email", "ada@example.test"),
        ("Message", "A message of enough length."),
    ];

    internal static void Register(IServiceCollection services, bool withTemplate = true)
    {
        var builder = new ForgeCmsBuilder(services).AddForm<ContactForm>("contact");
        if (withTemplate)
        {
            _ = builder.ReplaceTemplate<FormTemplate<ContactForm>, ContactFormView>();
        }
    }

    internal static SeedPage ContactPage { get; } =
        new("pages/contact.md", "Contact", "Write to us.\n\n:::form{name=\"contact\"}\n:::");

    internal static async Task<FormHost> StartAsync(
        Action<FormEndpointOptions>? options = null,
        Action<IServiceCollection>? services = null,
        bool withTemplate = true,
        IReadOnlyList<SeedPage>? extraPages = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var events = new RecordingEventHandler<FormSubmitted>();
        var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [
                .. StandardSite.Pages().Where(p => extraPages?.Any(e => e.Path == p.Path) != true),
                ContactPage,
                .. extraPages ?? [],
            ],
            services: s =>
            {
                Register(s, withTemplate);
                _ = s.Configure<FormEndpointOptions>(o =>
                {
                    o.MinFillTime = TimeSpan.Zero;
                    options?.Invoke(o);
                });
                _ = s.AddSingleton<IEventHandler<FormSubmitted>>(events);
                services?.Invoke(s);
            },
            cancellationToken: cancellationToken
        );
        return new FormHost(host, events);
    }

    internal Task<RoutingResponse> GetAsync(string pathAndQuery, CancellationToken ct) =>
        SendAsync("GET", pathAndQuery, null, null, ct);

    internal Task<RoutingResponse> PostAsync(
        IEnumerable<(string Name, string Value)> fields,
        CancellationToken ct,
        string form = "contact",
        Action<HttpContext>? configure = null
    ) => SendAsync("POST", $"/_forgecms/forms/{form}", fields, configure, ct);

    internal async Task<RoutingResponse> SendAsync(
        string method,
        string pathAndQuery,
        IEnumerable<(string Name, string Value)>? fields,
        Action<HttpContext>? configure,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var split = pathAndQuery.Split('?', 2);
        var body = fields is null
            ? null
            : System.Text.Encoding.UTF8.GetBytes(
                string.Join('&', fields.Select(f => $"{Uri.EscapeDataString(f.Name)}={Uri.EscapeDataString(f.Value)}"))
            );
        var context = await Server.SendAsync(
            c =>
            {
                c.Request.Method = method;
                c.Request.Path = new PathString(split[0]);
                c.Request.QueryString = split.Length > 1 ? new QueryString("?" + split[1]) : QueryString.Empty;
                if (_cookies.Count > 0)
                {
                    c.Request.Headers.Cookie = string.Join("; ", _cookies.Select(p => $"{p.Key}={p.Value}"));
                }

                if (body is not null)
                {
                    c.Request.ContentType = "application/x-www-form-urlencoded";
                    c.Request.ContentLength = body.Length;
                    c.Request.Body = new MemoryStream(body);
                }

                configure?.Invoke(c);
            },
            ct
        );
        foreach (var cookie in context.Response.Headers.SetCookie)
        {
            var pair = cookie!.Split(';', 2)[0];
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            _cookies[pair[..eq]] = pair[(eq + 1)..];
        }

        using var reader = new StreamReader(context.Response.Body);
        return new RoutingResponse(
            context.Response.StatusCode,
            context.Response.Headers,
            await reader.ReadToEndAsync(ct)
        );
    }

    /// <summary>Reads the value of a hidden input of the rendered form.</summary>
    internal static string Hidden(string html, string name)
    {
        var match = Regex.Match(html, $"<input type=\"hidden\" name=\"{Regex.Escape(name)}\" value=\"([^\"]*)\">");
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : throw new InvalidOperationException(name);
    }

    /// <summary>The fields of a valid submission plus the hidden fields of the form on <paramref name="html"/>.</summary>
    internal static List<(string Name, string Value)> WithHidden(
        string html,
        params (string Name, string Value)[] fields
    ) =>
        [
            .. fields,
            ("__RequestVerificationToken", Hidden(html, "__RequestVerificationToken")),
            ("forge-form", Hidden(html, "forge-form")),
            ("forge-website", string.Empty),
        ];

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        Events.Dispose();
    }
}
