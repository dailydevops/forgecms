using System.Threading.RateLimiting;
using ForgeCMS.Sample;
using ForgeCMS.Sample.Authentication;
using ForgeCMS.ServiceDefaults;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Roles;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Http;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Kroki;
using NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid;
using NetEvolve.ForgeCMS.Plugins.Seo;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

// --export <directory> [--overwrite] runs the static export instead of listening. The flags are removed before the host
// builder reads the arguments, so they never become configuration keys.
var export = ExportCommand.Parse(args, out var hostArgs, out var argumentError);
if (argumentError is not null)
{
    await Console
        .Error.WriteLineAsync($"Invalid arguments: {argumentError} Usage: --export <directory> [--overwrite]")
        .ConfigureAwait(false);
    return ExportCommand.InvalidArguments;
}

var builder = WebApplication.CreateBuilder(hostArgs);
builder.AddServiceDefaults();
if (builder.Configuration.GetValue<bool>("Sample:StaticWebAssets"))
{
    // Opt-in for runs of the unpublished project outside Development (the end-to-end tests): serves /_content/ of the theme and the plugins.
    _ = builder.WebHost.UseStaticWebAssets();
}

if (export is not null)
{
    // Framework information lines (such as the physical paths of static files) do not belong in the export summary.
    _ = builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
}

// The content root comes from ForgeCms:ContentRoot (environment variable ForgeCms__ContentRoot) and defaults to ./content.
// The audit directory (used by the audit file store) must lie outside the project directory, the content root and wwwroot.
builder
    .Services.AddForgeCms(o => o.Audit.DataDirectory = Path.Combine(Path.GetTempPath(), "forgecms-sample-audit"))
    .AddFlatFileStore()
    .AddSeo()
    .AddMermaid()
    // The Markdig pipeline sends synchronously and HttpClient.Send skips service discovery, so the address the AppHost hands over
    // (services__kroki__http__0) is used directly. Without it the default http://kroki cannot be resolved and the diagram source stays visible.
    .AddKroki(o =>
    {
        if (builder.Configuration["services:kroki:http:0"] is { Length: > 0 } kroki)
        {
            o.BaseUrl = new Uri(kroki);
        }
    })
    .AddForgeCmsTheme<DefaultTheme>();

// The request line of ASP.NET Core ("Request starting ... ?q=...") names the URL including the search text. This hides
// it, and the request lines of every other address, from the log. The trace tag url.query is redacted by AddServiceDefaults.
_ = builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

// The core processes no IP addresses: limiting the search per visitor is the host's job. This limits only the search
// address (the default /search) to 30 requests per minute and visitor address; adjust it behind a proxy (forwarded headers).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        context.Request.Path == "/search"
            ? RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }
            )
            : RateLimitPartition.GetNoLimiter("other")
    );
});

// Fail closed: the development handler exists only in Development. Switching it on anywhere else is a startup error,
// and no setting can register it outside Development.
var development = builder.Environment.IsDevelopment();
if (!development && builder.Configuration.GetValue<bool>(DevelopmentAuthHandler.EnabledKey))
{
    throw new InvalidOperationException(
        $"'{DevelopmentAuthHandler.EnabledKey}' is set, but the development authentication handler runs only in Development."
    );
}

if (development && DevelopmentAuthHandler.RoleClaimFor(builder.Configuration[DevelopmentAuthHandler.RoleKey]) is null)
{
    throw new InvalidOperationException($"'{DevelopmentAuthHandler.RoleKey}' must be admin, editor or author.");
}

var authentication = builder.Services.AddAuthentication(development ? DevelopmentAuthHandler.SchemeName : "Cookies");
if (development)
{
    _ = authentication.AddScheme<AuthenticationSchemeOptions, DevelopmentAuthHandler>(
        DevelopmentAuthHandler.SchemeName,
        null
    );
}
else
{
    // Placeholder scheme that nobody can sign in to: every protected request is refused (401 or 403). Replace it with
    // a real scheme (for example OpenID Connect) before the sample serves any editor.
    _ = authentication.AddCookie(o =>
    {
        o.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
}

builder.Services.AddAuthorization();
builder.Services.AddForgeCmsAdmin(o =>
{
    o.RequirePolicy(p =>
        p.RequireAuthenticatedUser()
            .RequireClaim(
                "role",
                DevelopmentAuthHandler.AdminRole,
                DevelopmentAuthHandler.EditorRole,
                DevelopmentAuthHandler.AuthorRole
            )
    );
    o.MapRoles("role", DevelopmentAuthHandler.AdminRole, AdminRole.Admin);
    o.MapRoles("role", DevelopmentAuthHandler.EditorRole, AdminRole.Editor);
    o.MapRoles("role", DevelopmentAuthHandler.AuthorRole, AdminRole.Author);
});

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();

// The admin is its own pipeline branch. The call order relative to UseRouting and MapForgeCms does not matter.
app.MapForgeCmsAdmin("/cms");

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapDefaultEndpoints();
app.MapForgeCms();

if (export is not null)
{
    // Built, not started: no port is opened and no hosted service runs.
    return await export.RunAsync(app, Console.Out, Console.Error, CancellationToken.None).ConfigureAwait(false);
}

await app.RunAsync().ConfigureAwait(false);
return 0;
