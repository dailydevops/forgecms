# Forms

A form puts a typed contact form on a page. The core validates the input, protects the endpoint and publishes the Pulse event `FormSubmitted`. **The core stores nothing**: a handler of yours decides what happens with a submission, for example sending a mail.

## Register a form

**1. The form type.** A class with a parameterless constructor. Its public properties with a setter are bound by name and validated with DataAnnotations; `IValidatableObject` works as well.

```csharp
using System.ComponentModel.DataAnnotations;

public sealed class ContactForm
{
    [Required, StringLength(80)]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(10)]
    public string Message { get; set; } = string.Empty;
}
```

Property types: `string`, numbers, `bool`, enums, dates and a `Nullable` of these. Any other type makes `AddForm` throw an `ArgumentException` at start. An empty optional number or date is `null`; a non-nullable number that is posted empty is a field error. A `bool` is true when the field is posted (a checked checkbox).

**2. A component for the slot `FormTemplate<TForm>`.** It renders a `form` element that posts to `Model.ActionUrl` and carries three hidden fields. The component receives a `FormModel<TForm>`:

| Member | Use |
| --- | --- |
| `Form` | The instance: empty on a fresh page, with the submitted values after a failed validation |
| `Errors` | Messages by property name; the key `""` holds messages about the form as a whole |
| `ActionUrl` | The address to post to |
| `AntiforgeryFieldName`, `AntiforgeryToken` | A hidden field, new for every response |
| `TimestampFieldName`, `Timestamp` | A hidden field with a signed value; render it unchanged |
| `HoneypotFieldName` | A field that people never see: render it empty and keep it empty |
| `Succeeded` | `true` on the page the visitor lands on after success: show a notice instead of the form |

```razor
@inherits FormTemplate<ContactForm>

@if (Model.Succeeded)
{
    <p id="form-contact" role="status">Thank you, your message was sent.</p>
}
else
{
    <form id="form-contact" method="post" action="@Model.ActionUrl">
        <input type="hidden" name="@Model.AntiforgeryFieldName" value="@Model.AntiforgeryToken" />
        <input type="hidden" name="@Model.TimestampFieldName" value="@Model.Timestamp" />
        <input type="text" name="@Model.HoneypotFieldName" value="" hidden tabindex="-1" autocomplete="off" />

        <label>Name <input name="Name" value="@Model.Form.Name" /></label>
        @if (Model.Errors.TryGetValue("Name", out var nameErrors))
        {
            <ul>@foreach (var message in nameErrors) { <li>@message</li> }</ul>
        }
        @* Email and Message the same way *@
        <button>Send</button>
    </form>
}
```

Hide the honeypot with the `hidden` attribute or a CSS class. Do not use `style="..."`: the default content security policy (`style-src 'self'`) blocks inline styles, and a visible honeypot would be filled by people.

The anchor `id="form-{name}"` matters: the redirect after a successful submission points to `#form-{name}`.

**3. The registration.**

```csharp
builder
    .Services.AddForgeCms()
    .AddFlatFileStore()
    .AddForgeCmsTheme<DefaultTheme>()
    .AddForm<ContactForm>("contact")
    .ReplaceTemplate<FormTemplate<ContactForm>, ContactFormComponent>();
```

The name has letters, digits, `-` and `_`. A form without a component stops the host at start. `MapForgeCms()` maps the form endpoint when a form is registered.

## Put the form on a page

Write the directive on a page of its own line; the leaf form works too:

```markdown
:::form{name="contact"}
:::

::form{name="contact"}
```

A name that is not registered renders nothing. A placeholder comment that no registered form owns (for example one written by hand into a fragment) is removed from the page and logged as a warning, so the raw comment never reaches the visitor. The form is rendered for every request (like a dynamic slot): the antiforgery token and the timestamp are fresh, and the page is sent with `Cache-Control: private, no-cache`. The cached page itself stays one entry for all visitors.

## What happens on a submission

Visitors post `application/x-www-form-urlencoded` to `/_forgecms/forms/{name}`. The checks run in this order:

| Step | Failure |
| --- | --- |
| Rate limit: 5 submissions per minute per client address | `429` with `Retry-After` |
| Body limits: media type, 32 KiB, at most 64 fields | `415`, `413` or `400` |
| Antiforgery token and cookie | `400` |
| Form token (signed; must be for this form, not from the future, at most 24 hours old) | `400` |
| Honeypot filled, or submitted less than 3 seconds after the form was rendered | **dropped** |
| Binding and DataAnnotations validation | page rendered again, status `422`, with the messages |
| Every registered `ICaptchaProvider` accepts | page rendered again, status `422`, message in `Errors[""]` |
| `FormSubmitted` is published; a handler failed | page rendered again, status `500`, generic message in `Errors[""]` |

A dropped submission looks like success (same redirect) and publishes no event, so a bot learns nothing. After success the answer is `303` to the page with `?form-sent={name}#form-{name}`; the page then renders the form with `Succeeded` set.

The page that is rendered again after a failed validation is the page the form was on, rendered the way a `GET` would (a draft is shown only to those who may preview it). It is never cached, has `Cache-Control: no-store` and no `ETag`, and is **not** counted as a page view (only the `GET` is). The minimum fill time keeps counting from the first rendering, so fixing a typo quickly is not dropped.

## Handle the event

`FormSubmitted` carries `FormName`, `Form` (the validated instance, of the registered type) and `SubmittedAt`. Register an `IEventHandler<FormSubmitted>`. The dispatcher still isolates handler failures (the other handlers run, the failure is logged with the handler name), but the form endpoint notices that any handler of `FormSubmitted` failed. It then logs an error and renders the page again with status `500` and the generic message "Your message could not be sent. Please try again later." in `Errors[""]`, keeping the visitor's input, instead of redirecting to the success page. The other handlers have run by then, so a retry can deliver the submission to them twice: make handlers idempotent or tolerant of repeats.

## Captcha

Implement `ICaptchaProvider` and register it as a service. It receives the request (the posted captcha response is in `Request.Form`). All registered providers must accept. The core ships none.

## Operating notes

- **Cookie.** The antiforgery cookie is set on pages that embed a form, and only there. This is the one exception to "the core sets no cookie"; see [Data flow](data-flow.md).
- **Data protection keys.** The form token and the antiforgery token use the data protection key ring. Keep it persistent and shared between instances, or tokens of a restarted or second instance are rejected with `400`.
- **Behind a proxy**, enable forwarded headers (`UseForwardedHeaders`) before `MapForgeCms()`. Otherwise every visitor has the address of the proxy and shares one rate limit.
- **Static export.** A page with a form needs a request, so the static export refuses it, even when its address is listed in `DynamicSlotOptions.ExportablePaths`. The export reports that page as failed and continues.
- **Content security policy.** The form posts to the same origin, so the default `form-action 'self'` is enough.
- The limits (5 per minute, 32 KiB, 3 seconds, 24 hours) are fixed in this version.
