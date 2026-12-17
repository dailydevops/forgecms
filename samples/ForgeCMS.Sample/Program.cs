using ForgeCMS.Sample.Authentication;
using Microsoft.AspNetCore.Authentication;
using NetEvolve.ForgeCMS.Admin.Authorization;
using NetEvolve.ForgeCMS.Admin.Shell;

var builder = WebApplication.CreateBuilder(args);

// The development handler signs in a fixed synthetic user. There is no other scheme in the sample,
// so outside Development the host refuses to start instead of falling back to an open admin.
if (!builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "The sample has no authentication scheme outside Development. Register a real scheme before running it elsewhere."
    );
}

builder
    .Services.AddAuthentication(DevelopmentAuthHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DevelopmentAuthHandler>(DevelopmentAuthHandler.SchemeName, null);
builder.Services.AddForgeCmsAdmin(o => o.RequirePolicy(p => p.RequireClaim("role", DevelopmentAuthHandler.AdminRole)));

var app = builder.Build();
app.MapForgeCmsAdmin("/cms");
app.Run();
