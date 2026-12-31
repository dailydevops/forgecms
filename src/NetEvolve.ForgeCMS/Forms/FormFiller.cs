namespace NetEvolve.ForgeCMS.Forms;

using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Replaces the form placeholders of a page by the forms rendered for this request, with fresh tokens.</summary>
internal sealed partial class FormFiller(
    IOptions<FormEndpointOptions> options,
    IHttpContextAccessor accessor,
    IAntiforgery antiforgery,
    FormToken tokens,
    FormSubmissionState state,
    ILogger<FormFiller> logger
)
{
    /// <summary>Fills every placeholder; <paramref name="render"/> renders a slot with its model to HTML.</summary>
    internal async ValueTask<string> FillAsync(
        string html,
        Func<Type, ForgeModel, ValueTask<string>> render,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var context = accessor.HttpContext ?? throw new InvalidOperationException("A form is rendered for a request.");
        var rendered = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in FormMarker.Pattern().Matches(html))
        {
            var name = match.Groups[1].Value;
            if (rendered.ContainsKey(name))
            {
                continue;
            }

            if (options.Value.Forms.TryGetValue(name, out var form))
            {
                rendered[name] = await render(form.Slot, Model(form, context)).ConfigureAwait(false);
            }
            else
            {
                // A placeholder that no registered form owns (a fragment that reached the page without the directive, or markup written by hand): nothing is rendered.
                LogUnknownForm(logger, LogText.Clean(name));
                rendered[name] = string.Empty;
            }
        }

        return FormMarker.Pattern().Replace(html, m => rendered.GetValueOrDefault(m.Groups[1].Value, string.Empty));
    }

    private ForgeModel Model(FormRegistration form, HttpContext context)
    {
        var submission = state.For(form.Name);
        var succeeded = submission is null && context.Request.Query[FormFields.SentQuery] == form.Name;
        var set = antiforgery.GetAndStoreTokens(context);
        return form.Model(
            submission?.Form ?? form.Create(),
            submission?.Errors ?? new Dictionary<string, IReadOnlyList<string>>(),
            new Uri(context.Request.PathBase.Add(FormFields.Route + form.Name).ToUriComponent(), UriKind.Relative),
            set.RequestToken ?? string.Empty,
            submission?.Token ?? tokens.Create(form.Name, context.Request.Path.Value ?? "/"),
            succeeded
        );
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The page holds the placeholder of the form '{Form}', which is not registered; the placeholder is removed and no form is rendered."
    )]
    private static partial void LogUnknownForm(ILogger logger, string form);
}
