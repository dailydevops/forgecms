namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>Talks to the Nu HTML Checker (<c>ghcr.io/validator/validator</c>) and reads its JSON answer.</summary>
internal static partial class HtmlChecker
{
    /// <summary>Reads the JSON the checker answers with (<c>?out=json</c>).</summary>
    internal static HtmlCheckResult Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var errors = new List<string>();
        var warnings = new List<string>();
        if (document.RootElement.TryGetProperty("messages", out var messages))
        {
            foreach (var message in messages.EnumerateArray())
            {
                var type = Text(message, "type");
                var line = message.TryGetProperty("lastLine", out var l) ? l.ToString() : "?";
                var column = message.TryGetProperty("lastColumn", out var c) ? c.ToString() : "?";
                var text = $"{line}:{column} {Text(message, "message")} {Text(message, "extract")}".TrimEnd();
                if (type is "error" or "non-document-error")
                {
                    errors.Add(text);
                }
                else if (Text(message, "subType") == "warning")
                {
                    warnings.Add(text);
                }
            }
        }

        return new HtmlCheckResult(errors, warnings);
    }

    /// <summary>Removes the Blazor framework attributes <c>_bl_&lt;guid&gt;</c> from browser DOM HTML; nothing else.</summary>
    internal static string StripBlazorAttributes(string html) => BlazorAttribute().Replace(html, string.Empty);

    // A whole attribute: leading space, the name (_bl_ plus hex and dashes only), an optional value.
    [GeneratedRegex("""\s_bl_[0-9a-fA-F-]+(?=[\s/>=])(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s>]+))?""")]
    private static partial Regex BlazorAttribute();

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    /// <summary>Posts <paramref name="html"/> to the checker at <paramref name="checker"/> and reads the answer.</summary>
    internal static async Task<HtmlCheckResult> CheckAsync(
        HttpClient client,
        Uri checker,
        string html,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var content = new StringContent(html, Encoding.UTF8, "text/html");
        // The checker refuses every request without a User-Agent header with 400.
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(checker, "?out=json"))
        {
            Content = content,
        };
        request.Headers.UserAgent.ParseAdd("ForgeCMS-quality-tests/1.0");
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            // The checker explains a refusal in the body.
            var excerpt = body.Length > 500 ? body[..500] : body;
            throw new HttpRequestException(
                $"The Nu HTML Checker answered {(int)response.StatusCode} ({response.ReasonPhrase}): {excerpt}"
            );
        }

        return Parse(body);
    }
}
