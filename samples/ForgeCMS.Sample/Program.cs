using ForgeCMS.Sample.Authentication;
using ForgeCMS.ServiceDefaults;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Http;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Theme.Standard;
using NetEvolve.ForgeCMS.Theming;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

// The content root comes from ForgeCms:ContentRoot (environment variable ForgeCms__ContentRoot) and defaults to ./content.
builder.Services.AddForgeCms().AddFlatFileStore().AddForgeCmsTheme<DefaultTheme>();

// Fail closed: the development handler exists only in Development. Switching it on anywhere else is a startup error,
// and no setting can register it outside Development.
var development = builder.Environment.IsDevelopment();
if (!development && builder.Configuration.GetValue<bool>(DevelopmentAuthHandler.EnabledKey))
{
    throw new InvalidOperationException(
        $"'{DevelopmentAuthHandler.EnabledKey}' is set, but the development authentication handler runs only in Development."
    );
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
    o.RequirePolicy(p => p.RequireAuthenticatedUser().RequireClaim("role", DevelopmentAuthHandler.AdminRole))
);

var app = builder.Build();

app.UseForgeCmsSecurityHeaders();

// The admin is its own pipeline branch and must come before the host's routing: otherwise the host's routing
// matches the ForgeCMS fallback for the admin prefix first and the admin never runs. See issue #212.
app.MapForgeCmsAdmin("/cms");

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseForgeCmsCompression();
app.MapStaticAssets();
app.MapDefaultEndpoints();
app.MapForgeCms();
app.Run();
