namespace NetEvolve.ForgeCMS.Tests.Integration.Forms;

using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Forms;

/// <summary>Contact forms on pages (FR-47): rendering, validation, spam protection, rate limit.</summary>
public partial class FormTests
{
    private const string SentLocation = "/contact?form-sent=contact#form-contact";

    [Test]
    public async Task Page_WithTheDirective_RendersTheFormWithFreshTokens_AndReusesTheCachedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);

        var first = await host.GetAsync("/contact", ct);
        var second = await host.GetAsync("/contact", ct);

        _ = await Assert.That(first.Status).IsEqualTo(200);
        _ = await Assert.That(first.Body).Contains("<form id=\"form-contact\"").And.DoesNotContain("forge:dynamic");
        _ = await Assert.That(first.Header("Cache-Control")).Contains("no-cache");
        _ = await Assert
            .That(FormHost.Hidden(first.Body, "__RequestVerificationToken"))
            .IsNotEqualTo(FormHost.Hidden(second.Body, "__RequestVerificationToken"));
        _ = await Assert.That(host.Host.Parts.Counter.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task Page_RendersTheFormOnce_ForSnapshot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);

        var page = await host.GetAsync("/contact", ct);

        var scrubbed = HiddenValue().Replace(page.Body, "value=\"[token]\"");
        _ = await Verify(scrubbed, "html");
    }

    [Test]
    public async Task Submit_WithValidInput_RedirectsAndPublishesOneEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(303);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(SentLocation);
        var events = host.Events.Events;
        _ = await Assert.That(events.Count).IsEqualTo(1);
        _ = await Assert.That(events[0].FormName).IsEqualTo("contact");
        _ = await Assert.That(((ContactForm)events[0].Form).Email).IsEqualTo("ada@example.test");
        var landing = await host.GetAsync("/contact", ct);
        _ = await Assert.That(landing.Body).DoesNotContain("class=\"sent\"");
        var sent = await host.GetAsync("/contact?form-sent=contact", ct);
        _ = await Assert.That(sent.Body).Contains("class=\"sent\"");
    }

    [Test]
    public async Task Submit_WithInvalidInput_RendersThePageAgainWithMessages_AndNoEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(
            FormHost.WithHidden(
                page.Body,
                ("Name", "<script>alert(1)</script>"),
                ("Email", "nope"),
                ("Message", "short"),
                ("Age", "abc")
            ),
            ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(422);
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
        _ = await Assert.That(response.Body).Contains("<article class=\"page\">");
        _ = await Assert
            .That(response.Body)
            .Contains("&lt;script&gt;alert(1)&lt;/script&gt;")
            .And.DoesNotContain("<script>alert");
        _ = await Assert.That(response.Body).Contains("data-errors=\"Email\"").And.Contains("data-errors=\"Message\"");
        _ = await Assert.That(response.Body).Contains("The value is not valid.");
        _ = await Assert.That(response.Body).Contains("action=\"/_forgecms/forms/contact\"");
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Submit_InvalidTwiceAndThenValid_PublishesExactlyOneEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);
        var first = await host.PostAsync(
            FormHost.WithHidden(page.Body, ("Name", "A"), ("Email", "x"), ("Message", "y")),
            ct
        );
        var second = await host.PostAsync(
            FormHost.WithHidden(first.Body, ("Name", "A"), ("Email", "x"), ("Message", "y")),
            ct
        );

        var third = await host.PostAsync(FormHost.WithHidden(second.Body, FormHost.Valid), ct);

        _ = await Assert.That(first.Status).IsEqualTo(422);
        _ = await Assert.That(second.Status).IsEqualTo(422);
        _ = await Assert.That(third.Status).IsEqualTo(303);
        _ = await Assert.That(third.Header("Location")).IsEqualTo(SentLocation);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Submit_WithFilledHoneypot_LooksLikeSuccess_AndPublishesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);
        var fields = FormHost.WithHidden(page.Body, FormHost.Valid);
        fields[^1] = ("forge-website", "https://spam.example.test");

        var response = await host.PostAsync(fields, ct);

        _ = await Assert.That(response.Status).IsEqualTo(303);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(SentLocation);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Submit_TooFast_LooksLikeSuccess_AndPublishesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            o => o.MinFillTime = TimeSpan.FromHours(1),
            cancellationToken: ct
        );
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(303);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(SentLocation);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Submit_AfterTheMinimumFillTime_IsAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            o => o.MinFillTime = TimeSpan.FromMilliseconds(100),
            cancellationToken: ct
        );
        var page = await host.GetAsync("/contact", ct);
        await Task.Delay(300, ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(303);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Submit_BeyondTheRateLimit_Answers429WithRetryAfter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(o => o.PermitLimit = 2, cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);
        var fields = FormHost.WithHidden(page.Body, FormHost.Valid);

        var first = await host.PostAsync(fields, ct);
        var second = await host.PostAsync(fields, ct);
        var third = await host.PostAsync(fields, ct);

        _ = await Assert.That(first.Status).IsEqualTo(303);
        _ = await Assert.That(second.Status).IsEqualTo(303);
        _ = await Assert.That(third.Status).IsEqualTo(429);
        _ = await Assert
            .That(int.Parse(third.Header("Retry-After"), System.Globalization.CultureInfo.InvariantCulture))
            .IsGreaterThan(0);
    }

    [Test]
    public async Task Submit_FromAnotherAddress_HasItsOwnRateLimit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(o => o.PermitLimit = 1, cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);
        var fields = FormHost.WithHidden(page.Body, FormHost.Valid);
        _ = await host.PostAsync(fields, ct);

        var blocked = await host.PostAsync(fields, ct);
        var other = await host.PostAsync(fields, ct, configure: c =>
            c.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.0.2.7")
        );

        _ = await Assert.That(blocked.Status).IsEqualTo(429);
        _ = await Assert.That(other.Status).IsEqualTo(303);
    }

    [Test]
    public async Task Submit_WithoutTheAntiforgeryToken_Answers400(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);
        var fields = FormHost.WithHidden(page.Body, FormHost.Valid).Where(f => f.Name != "__RequestVerificationToken");

        var response = await host.PostAsync(fields, ct);

        _ = await Assert.That(response.Status).IsEqualTo(400);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Submit_WithATamperedOrExpiredTimestamp_Answers400(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            o => o.MaxAge = TimeSpan.FromMilliseconds(100),
            cancellationToken: ct
        );
        var page = await host.GetAsync("/contact", ct);
        var tampered = FormHost.WithHidden(page.Body, FormHost.Valid);
        tampered[^2] = ("forge-form", "tampered");
        await Task.Delay(300, ct);

        var forged = await host.PostAsync(tampered, ct);
        var expired = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(forged.Status).IsEqualTo(400);
        _ = await Assert.That(expired.Status).IsEqualTo(400);
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Submit_WithAnOversizedBody_Answers413(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(o => o.MaxBodyBytes = 1024, cancellationToken: ct);
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(
            FormHost.WithHidden(page.Body, ("Name", "Ada"), ("Message", new string('x', 4000))),
            ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(413);
    }

    [Test]
    public async Task Submit_ToAnUnknownForm_Answers404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);

        var response = await host.PostAsync([("a", "b")], ct, form: "other");

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Submit_WithoutAFormBody_Answers415(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(cancellationToken: ct);

        var response = await host.SendAsync("POST", "/_forgecms/forms/contact", null, null, ct);

        _ = await Assert.That(response.Status).IsEqualTo(415);
    }

    [Test]
    public async Task Submit_WithAFailingCaptcha_RendersAgain_AndPublishesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FormHost.StartAsync(
            services: s => _ = s.AddSingleton<ICaptchaProvider>(new RejectingCaptcha()),
            cancellationToken: ct
        );
        var page = await host.GetAsync("/contact", ct);

        var response = await host.PostAsync(FormHost.WithHidden(page.Body, FormHost.Valid), ct);

        _ = await Assert.That(response.Status).IsEqualTo(422);
        _ = await Assert.That(response.Body).Contains("The captcha check failed.");
        _ = await Assert.That(host.Events.Events.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Start_WithAFormWithoutATemplate_Fails()
    {
        var exception = await Assert
            .That(async () => await FormHost.StartAsync(withTemplate: false, cancellationToken: CancellationToken.None))
            .Throws<Microsoft.Extensions.Options.OptionsValidationException>();

        _ = await Assert.That(exception!.Message).Contains("contact");
    }

    [GeneratedRegex("value=\"[^\"]+\"(?=>)")]
    private static partial Regex HiddenValue();

    private sealed class RejectingCaptcha : ICaptchaProvider
    {
        public ValueTask<bool> VerifyAsync(
            Microsoft.AspNetCore.Http.HttpContext context,
            CancellationToken cancellationToken
        ) => ValueTask.FromResult(false);
    }
}
