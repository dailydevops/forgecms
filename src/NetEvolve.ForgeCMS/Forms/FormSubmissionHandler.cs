namespace NetEvolve.ForgeCMS.Forms;

using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using NetEvolve.ForgeCMS.Abstractions.Forms;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// Handles the form POST. Order: rate limit, body limits, antiforgery, form token, honeypot and fill time (dropped
/// submissions look like success), bind and validate, captcha, event.
/// </summary>
internal sealed class FormSubmissionHandler(
    IOptions<FormEndpointOptions> options,
    FormRateLimiter limiter,
    IAntiforgery antiforgery,
    FormToken tokens,
    TimeProvider time,
    FormSubmissionState state,
    IMediator mediator,
    IEnumerable<ICaptchaProvider> captchas,
    ForgeCmsEndpoint pages
)
{
    private const string UrlEncoded = "application/x-www-form-urlencoded";
    private const string CaptchaFailed = "The captcha check failed.";

    internal async Task HandleAsync(HttpContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var request = context.Request;
        var response = context.Response;
        var settings = options.Value;
        response.Headers.CacheControl = "no-store";

        if (request.RouteValues["name"] is not string name || !settings.Forms.TryGetValue(name, out var registration))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (!limiter.TryAcquire(context, out var wait))
        {
            response.StatusCode = StatusCodes.Status429TooManyRequests;
            response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds))
                .ToString(CultureInfo.InvariantCulture);
            return;
        }

        if (
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !UrlEncoded.Equals(mediaType.MediaType.Value, StringComparison.OrdinalIgnoreCase)
        )
        {
            response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return;
        }

        if (request.ContentLength > settings.MaxBodyBytes)
        {
            response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        var fields = await ReadAsync(context, settings, ct).ConfigureAwait(false);
        if (fields is null)
        {
            return;
        }

        try
        {
            await antiforgery.ValidateRequestAsync(context).ConfigureAwait(false);
        }
        catch (AntiforgeryValidationException)
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var token = fields[FormFields.Timestamp].ToString();
        var age = time.GetUtcNow();
        if (!tokens.TryRead(token, name, out var issued, out var page) || age - issued > settings.MaxAge)
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // Dropped on purpose without a hint: a bot must not learn which check it failed.
        if (!string.IsNullOrEmpty(fields[FormFields.Honeypot]) || age - issued < settings.MinFillTime)
        {
            Sent(context, name, page);
            return;
        }

        var form = registration.Create();
        var errors = FormBinder.BindAndValidate(registration, form, fields);
        if (errors.Count == 0 && !await CaptchaAcceptsAsync(context, ct).ConfigureAwait(false))
        {
            errors[string.Empty] = [CaptchaFailed];
        }

        if (errors.Count > 0)
        {
            await RenderAgainAsync(context, new FormSubmission(name, form, errors, token), page, ct)
                .ConfigureAwait(false);
            return;
        }

        await mediator
            .PublishAsync(
                new FormSubmitted
                {
                    FormName = name,
                    Form = form,
                    SubmittedAt = age,
                },
                ct
            )
            .ConfigureAwait(false);
        Sent(context, name, page);
    }

    // Reads the form with its own limits, so that an oversized or malformed body ends here and not inside the antiforgery check.
    private static async Task<IFormCollection?> ReadAsync(
        HttpContext context,
        FormEndpointOptions settings,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = settings.MaxBodyBytes;
        }

        context.Features.Set<IFormFeature>(
            new FormFeature(
                context.Request,
                new FormOptions
                {
                    ValueCountLimit = 64,
                    KeyLengthLimit = 256,
                    ValueLengthLimit = settings.MaxBodyBytes,
                }
            )
        );
        try
        {
            return await context.Request.ReadFormAsync(ct).ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        }
        catch (BadHttpRequestException ex)
        {
            context.Response.StatusCode = ex.StatusCode;
        }
        catch (IOException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
        }

        return null;
    }

    private async Task<bool> CaptchaAcceptsAsync(HttpContext context, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var captcha in captchas)
        {
            if (!await captcha.VerifyAsync(context, ct).ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }

    private static void Sent(HttpContext context, string name, string page)
    {
        var response = context.Response;
        response.StatusCode = StatusCodes.Status303SeeOther;
        response.Headers.Location =
            context.Request.PathBase.Add(new PathString(page)).ToUriComponent()
            + $"?{FormFields.SentQuery}={Uri.EscapeDataString(name)}#form-{name}";
    }

    // The page the form is on answers as it would for a GET, with the submission in the scoped state; the draft check,
    // the cache and the fill are the ones of the page endpoint. The answer is a 422 and never stored.
    private async Task RenderAgainAsync(
        HttpContext context,
        FormSubmission submission,
        string page,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        state.Current = submission;
        var request = context.Request;
        request.Method = HttpMethods.Get;
        request.Path = new PathString(page);
        request.QueryString = QueryString.Empty;
        _ = request.Headers.Remove(HeaderNames.IfNoneMatch);
        context.Response.OnStarting(
            static r =>
            {
                var response = (HttpResponse)r;
                if (response.StatusCode == StatusCodes.Status200OK)
                {
                    response.StatusCode = StatusCodes.Status422UnprocessableEntity;
                    response.Headers.CacheControl = "no-store";
                    _ = response.Headers.Remove(HeaderNames.ETag);
                }

                return Task.CompletedTask;
            },
            context.Response
        );
        await pages.HandleAsync(context, ct).ConfigureAwait(false);
    }
}
