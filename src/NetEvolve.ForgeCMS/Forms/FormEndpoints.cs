namespace NetEvolve.ForgeCMS.Forms;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

/// <summary>Maps the form POST; nothing is mapped while no form is registered, so a host without forms answers as before.</summary>
internal static class FormEndpoints
{
    internal static void Map(WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<FormEndpointOptions>>().Value.Forms.Count == 0)
        {
            return;
        }

        _ = app.MapPost(FormFields.Route + "{name}", static context =>
                context
                    .RequestServices.GetRequiredService<FormSubmissionHandler>()
                    .HandleAsync(context, context.RequestAborted)
            )
            .WithDisplayName("ForgeCMS form");
    }
}
