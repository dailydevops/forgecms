namespace NetEvolve.ForgeCMS.Tests.Unit.Forms;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Unit.Site;
using NetEvolve.Pulse.Extensibility;

public class FormSubmissionTests
{
    private const string Route = "/_forgecms/forms/contact";

    private sealed class Events : IEventHandler<FormSubmitted>
    {
        public List<FormSubmitted> Received { get; } = [];

        public bool Fail { get; set; }

        public Task HandleAsync(FormSubmitted message, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Received.Add(message);
            return Fail ? throw new InvalidOperationException("boom") : Task.CompletedTask;
        }
    }

    private sealed class Captcha(bool accept) : ICaptchaProvider
    {
        public ValueTask<bool> VerifyAsync(HttpContext context, CancellationToken ct) => ValueTask.FromResult(accept);
    }

    private sealed class Session : IAsyncDisposable
    {
        private SiteHost? _host;

        public SiteHost Host => _host!;

        public Events Events { get; } = new();

        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero));

        public async Task StartHostAsync(
            Action<IServiceCollection>? services,
            IReadOnlyList<Seed>? pages = null,
            CancellationToken ct = default
        )
        {
            ct.ThrowIfCancellationRequested();
            _host = await SiteHost.StartAsync(
                pages,
                configure: b =>
                {
                    _ = b.AddForm<ValidForm>("contact").ReplaceTemplate<FormTemplate<ValidForm>, ValidFormView>();
                    _ = b.Services.AddSingleton<IEventHandler<FormSubmitted>>(Events);
                    _ = b.Services.AddSingleton<TimeProvider>(Time);
                    _ = b.Services.Configure<FormEndpointOptions>(o =>
                    {
                        o.PermitLimit = 100;
                        o.MaxBodyBytes = 4096;
                    });
                    services?.Invoke(b.Services);
                },
                ct: ct
            );
        }

        public async Task<Reply> PostAsync(
            Dictionary<string, string> fields,
            string route = Route,
            string type = "application/x-www-form-urlencoded",
            bool antiforgery = true,
            Action<HttpRequest>? configure = null,
            CancellationToken ct = default
        )
        {
            ct.ThrowIfCancellationRequested();
            var context = new DefaultHttpContext { RequestServices = Host.Services };
            var tokens = Host.Services.GetRequiredService<IAntiforgery>().GetTokens(context);
            var cookie = context.Response.Headers.SetCookie.ToString();
            var all = new Dictionary<string, string>(fields);
            if (antiforgery)
            {
                all[tokens.FormFieldName] = tokens.RequestToken!;
            }

            using var content = new FormUrlEncodedContent(all);
            var body = await content.ReadAsByteArrayAsync(ct);
            var name = Host
                .Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AntiforgeryOptions>>()
                .Value.Cookie.Name;
            return await Host.SendAsync(
                "POST",
                route,
                r =>
                {
                    r.Scheme = "https";
                    r.ContentType = type;
                    r.ContentLength = body.Length;
                    r.Body = new MemoryStream(body);
                    r.Headers.Cookie =
                        $"{name}={tokens.CookieToken}" + (cookie.Length > 0 ? "; " + cookie.Split(';')[0] : "");
                    configure?.Invoke(r);
                },
                ct: ct
            );
        }

        public string Token(string page = "/about", string form = "contact") =>
            Host.Services.GetRequiredService<FormToken>().Create(form, page);

        public Dictionary<string, string> Valid(string page = "/about")
        {
            var token = Token(page);
            Time.Advance(TimeSpan.FromSeconds(10));
            return new() { ["Name"] = "Ada", ["forge-form"] = token };
        }

        public ValueTask DisposeAsync() => _host?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    private static async Task<Session> StartFormPageAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var session = new Session();
        await session.StartHostAsync(
            null,
            [.. SiteHost.Pages, new Seed("pages/contact.md", "Contact", ":::form{name=\"contact\"}\n:::")],
            ct: ct
        );
        return session;
    }

    private static async Task<Session> StartAsync(
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var session = new Session();
        await session.StartHostAsync(services, ct: ct);
        return session;
    }

    [Test]
    public async Task ValidSubmission_PublishesOnceAndRedirectsToThePage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);

        var response = await session.PostAsync(session.Valid(), ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(303);
        _ = await Assert.That(response.Headers.Location.ToString()).IsEqualTo("/about?form-sent=contact#form-contact");
        _ = await Assert.That(response.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        var published = await Assert.That(session.Events.Received).HasSingleItem();
        _ = await Assert.That(published!.FormName).IsEqualTo("contact");
        _ = await Assert.That(((ValidForm)published.Form).Name).IsEqualTo("Ada");
    }

    [Test]
    public async Task FormDirective_RendersWithAFreshTokenAndTheSentState(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartFormPageAsync(ct: ct);

        var first = await session.Host.GetAsync("/contact", ct: ct);
        var sent = await session.Host.GetAsync("/contact?form-sent=contact", ct: ct);

        _ = await Assert.That(first.Body).Contains("action=\"/_forgecms/forms/contact\"");
        _ = await Assert.That(first.Body).Contains("data-ok=\"False\"");
        _ = await Assert.That(first.Body).DoesNotContain("data-af=\"\"");
        _ = await Assert.That(sent.Body).Contains("data-ok=\"True\"");
        var token = first.Body.Split("data-token=\"")[1].Split('"')[0];
        var tokens = session.Host.Services.GetRequiredService<FormToken>();
        _ = await Assert.That(tokens.TryRead(token, "contact", out _, out var page)).IsTrue();
        _ = await Assert.That(page).IsEqualTo("/contact");
    }

    [Test]
    public async Task InvalidSubmission_KeepsTheTypedValuesAndShowsTheErrors(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartFormPageAsync(ct: ct);
        var fields = session.Valid("/contact");
        fields["Age"] = "old";

        var response = await session.PostAsync(fields, ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(422);
        _ = await Assert.That(response.Body).Contains("data-name=\"Ada\"");
        _ = await Assert.That(response.Body).Contains("data-errors=\"Age=The value is not valid.\"");
        _ = await Assert.That(response.Body).Contains($"data-token=\"{fields["forge-form"]}\"");
    }

    [Test]
    public async Task UnknownForm_Is404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);

        var response = await session.PostAsync(session.Valid(), "/_forgecms/forms/nope", ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    public async Task ExhaustedRateLimit_Is429WithRetryAfter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(
            s => s.Configure<FormEndpointOptions>(o => o.PermitLimit = 1),
            ct: ct
        );
        var fields = session.Valid();

        _ = await session.PostAsync(fields, ct: ct);
        var second = await session.PostAsync(fields, ct: ct);

        _ = await Assert.That(second.Status).IsEqualTo(429);
        _ = await Assert
            .That(int.Parse(second.Headers.RetryAfter.ToString(), System.Globalization.CultureInfo.InvariantCulture))
            .IsBetween(1, 60);
        _ = await Assert.That(session.Events.Received).HasSingleItem();
    }

    [Test]
    [Arguments("multipart/form-data; boundary=x")]
    [Arguments("application/json")]
    [Arguments("")]
    public async Task OtherContentType_Is415(string type, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);

        var response = await session.PostAsync(session.Valid(), type: type, ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(415);
        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task OversizedBody_Is413(bool declared, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);
        var fields = session.Valid();
        fields["Name"] = new string('a', 5000);

        var response = await session.PostAsync(
            fields,
            configure: r => r.ContentLength = declared ? 5500 : null,
            ct: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(413);
        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    public async Task TooManyFields_Is413(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);
        var fields = session.Valid();
        for (var i = 0; i < 70; i++)
        {
            fields["f" + i] = "x";
        }

        var response = await session.PostAsync(fields, ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(413);
    }

    [Test]
    public async Task MissingAntiforgeryOrToken_Is400(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);

        var noAntiforgery = await session.PostAsync(session.Valid(), antiforgery: false, ct: ct);
        var noToken = await session.PostAsync(new() { ["Name"] = "Ada" }, ct: ct);
        var otherForm = await session.PostAsync(
            new() { ["Name"] = "Ada", ["forge-form"] = session.Token(form: "other") },
            ct: ct
        );
        var old = session.Valid();
        session.Time.Advance(TimeSpan.FromHours(25));
        var expired = await session.PostAsync(old, ct: ct);

        foreach (var response in new[] { noAntiforgery, noToken, otherForm, expired })
        {
            _ = await Assert.That(response.Status).IsEqualTo(400);
        }

        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    public async Task HoneypotOrTooFast_LooksSentButPublishesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);
        var trap = session.Valid();
        trap["forge-website"] = "spam";

        var trapped = await session.PostAsync(trap, ct: ct);
        var fast = await session.PostAsync(new() { ["Name"] = "Ada", ["forge-form"] = session.Token() }, ct: ct);

        _ = await Assert.That(trapped.Status).IsEqualTo(303);
        _ = await Assert.That(fast.Status).IsEqualTo(303);
        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    public async Task InvalidInput_RendersThePageAsUnprocessableAndIsNeverStored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);
        var fields = session.Valid();
        fields["Age"] = "old";

        var response = await session.PostAsync(fields, ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(422);
        _ = await Assert.That(response.Headers.CacheControl.ToString()).IsEqualTo("no-store");
        _ = await Assert.That(response.Headers.ETag.ToString()).IsEmpty();
        _ = await Assert.That(response.Body).Contains("About us");
        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    public async Task RejectedCaptcha_IsUnprocessable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(s => s.AddSingleton<ICaptchaProvider>(new Captcha(false)), ct: ct);

        var response = await session.PostAsync(session.Valid(), ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(422);
        _ = await Assert.That(session.Events.Received).IsEmpty();
    }

    [Test]
    public async Task FailingHandler_IsNotReportedAsSent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var session = await StartAsync(ct: ct);
        session.Events.Fail = true;

        var response = await session.PostAsync(session.Valid(), ct: ct);

        _ = await Assert.That(response.Status).IsEqualTo(500);
        _ = await Assert.That(response.Headers.Location.ToString()).IsEmpty();
    }
}
